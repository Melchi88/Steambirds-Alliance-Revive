using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using SteambirdsShared;

namespace SteambirdsLauncher.Core;

public enum PortState { NoAnswer, Open, Closed, Elsewhere }

// One port of the server and what came back from it through the router's public address.
public sealed class PortCheck
{
    public string Name { get; init; } = "";
    public int Port { get; init; }
    public bool Tcp { get; init; }
    public bool Optional { get; init; }
    public PortState State { get; set; }
}

public enum InternetState
{
    NoRouter,       // no network with a router on this PC
    RouterSilent,   // the router does not answer UPnP: the public address is not known
    BehindNat,      // the router's outside address is not public (CGNAT, a second router)
    NoServer,       // no server of this PC is answering, so the ports cannot be tested
    OldServer,      // the running server does not take the test
    Direct,         // this PC holds the public address itself
    Open,           // every required port answered through the public address
    Closed,         // some ports answered and others did not
    Unconfirmed,    // no port answered: closed, or the router does not bring the packets back
    Elsewhere       // another server answers there: the router sends the port to something else
}

public sealed class PortTestResult
{
    public InternetState State { get; init; }
    public IPAddress? PublicAddress { get; init; }
    public IPAddress? RouterSide { get; init; }     // outside address of the router when it is not a public one
    public IPAddress? LocalAddress { get; init; }   // of this PC: where the router must forward to
    public List<PortCheck> Ports { get; init; } = new List<PortCheck>();
}

// Server > Network and multiplayer: the public address of this PC and whether each port of its server gets through the
// router. No service on the internet is asked: the router tells its outside address (UpnpGateway) and each port is tried by
// sending to that address from this PC, which the server answers when the router forwards the port here (NAT loopback).
// A router without NAT loopback never brings those packets back, so with no answer at all the ports are "not confirmed",
// never "closed".
public static class PortTest
{
    public static async Task<PortTestResult> RunAsync(ServerNetworkFile file, bool serverStarted, CancellationToken cancel)
    {
        List<LocalNetwork> networks = LocalNetworks.List().Where(n => !n.IsVpn).ToList();
        IPAddress route = DefaultRouteAddress();

        LocalNetwork? direct = networks.FirstOrDefault(n => n.Address.Equals(route) && IsPublic(n.Address));
        if (direct != null) return new PortTestResult { State = InternetState.Direct, PublicAddress = direct.Address, LocalAddress = direct.Address };

        // The network of the default route first.
        List<LocalNetwork> routed = networks.Where(n => n.Gateway != null).OrderBy(n => n.Address.Equals(route) ? 0 : 1).ToList();
        if (routed.Count == 0) return new PortTestResult { State = InternetState.NoRouter };

        IPAddress? outside = null;
        LocalNetwork home = routed[0];
        foreach (LocalNetwork network in routed)
        {
            outside = await UpnpGateway.ExternalAddressAsync(network, cancel);
            if (outside == null) continue;
            home = network;
            break;
        }
        if (outside == null) return new PortTestResult { State = InternetState.RouterSilent, LocalAddress = home.Address };
        if (!IsPublic(outside)) return new PortTestResult { State = InternetState.BehindNat, RouterSide = outside, LocalAddress = home.Address };

        PortTestResult Result(InternetState state, List<PortCheck>? ports = null) =>
            new PortTestResult { State = state, PublicAddress = outside, LocalAddress = home.Address, Ports = ports ?? new List<PortCheck>() };

        // The server of this PC on the loopback first: its instance is what the public address must bring back. A server
        // that just started may still be opening its login port.
        for (int i = 0; serverStarted && i < 10 && !NetworkCheck.IsTcpListening(file.HttpPort); i++) await Task.Delay(500, cancel);
        if (!NetworkCheck.IsTcpListening(file.HttpPort)) return Result(InternetState.NoServer);
        using var http = Http();
        (bool answered, string? instance) = await InfoAsync(http, IPAddress.Loopback, file.HttpPort, cancel);
        if (!answered) return Result(InternetState.NoServer);
        if (instance == null) return Result(InternetState.OldServer);

        List<PortCheck> checks = Ports(file);
        await ProbeAsync(outside, checks, instance, cancel);

        // An answer through the public address proves the router brings such packets back: only then is silence "closed".
        bool loops = checks.Any(c => c.State != PortState.NoAnswer);
        if (loops)
        {
            foreach (PortCheck check in checks.Where(c => c.State == PortState.NoAnswer)) check.State = PortState.Closed;
        }

        List<PortCheck> required = checks.Where(c => !c.Optional).ToList();
        InternetState state = required.All(c => c.State == PortState.Open) ? InternetState.Open
            : required.Any(c => c.State == PortState.Elsewhere) ? InternetState.Elsewhere
            : loops ? InternetState.Closed
            : InternetState.Unconfirmed;
        return Result(state, checks);
    }

    // The ports of network.json. The search port is only for the server list: players join over the internet without it.
    public static List<PortCheck> Ports(ServerNetworkFile file)
    {
        var ports = new List<PortCheck>
        {
            new PortCheck { Name = L.T("login"), Port = file.HttpPort, Tcp = true },
            new PortCheck { Name = "Nexus", Port = file.NexusPort }
        };
        int nexus = 2;
        foreach (int extra in file.ExtraNexusPorts) ports.Add(new PortCheck { Name = L.F("Nexus {0}", nexus++), Port = extra });
        ports.Add(new PortCheck { Name = L.T("tutorial"), Port = file.TutorialPort });
        ports.Add(new PortCheck { Name = L.T("dungeon"), Port = file.DungeonPort });
        ports.Add(new PortCheck { Name = L.T("open world"), Port = file.WorldPort });
        ports.Add(new PortCheck { Name = "Combat Sim", Port = file.CombatSimPort });
        ports.Add(new PortCheck { Name = L.T("server search"), Port = file.SearchPort, Optional = true });
        return ports;
    }

    // Asks every port at "address" whether the server "instance" is behind it (PortState.NoAnswer when nothing came back).
    public static async Task ProbeAsync(IPAddress address, List<PortCheck> ports, string instance, CancellationToken cancel)
    {
        using HttpClient http = Http();
        await Task.WhenAll(ports.Select(async port =>
        {
            if (!port.Tcp)
            {
                port.State = await AskUdpAsync(address, port.Port, instance, cancel);
                return;
            }
            (bool answered, string? answer) = await InfoAsync(http, address, port.Port, cancel);
            port.State = !answered ? PortState.NoAnswer : answer == instance ? PortState.Open : PortState.Elsewhere;
        }));
    }

    public static bool IsPublic(IPAddress address)
    {
        if (address.AddressFamily != AddressFamily.InterNetwork) return false;
        byte[] b = address.GetAddressBytes();
        return !(b[0] == 0 || b[0] == 10 || b[0] == 127 || b[0] >= 224 ||
                 (b[0] == 100 && b[1] >= 64 && b[1] <= 127) ||    // carrier grade NAT
                 (b[0] == 169 && b[1] == 254) ||
                 (b[0] == 172 && b[1] >= 16 && b[1] <= 31) ||
                 (b[0] == 192 && b[1] == 168) ||
                 (b[0] == 192 && b[1] == 0 && b[2] == 0));
    }

    // No proxy: the request must take the same way a player's does, straight to the address.
    private static HttpClient Http() =>
        new HttpClient(new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false }, disposeHandler: true)
        {
            Timeout = TimeSpan.FromSeconds(4),
            MaxResponseContentBufferSize = 256 * 1024
        };

    // GET /revive/info. Answered: something spoke HTTP there. Instance: that of a Steambirds server that says it, else null.
    private static async Task<(bool Answered, string? Instance)> InfoAsync(HttpClient http, IPAddress address, int port, CancellationToken cancel)
    {
        try
        {
            string body = await http.GetStringAsync("http://" + address + ":" + port + "/revive/info", cancel);
            using JsonDocument document = JsonDocument.Parse(body);
            JsonElement root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object &&
                root.TryGetProperty("game", out JsonElement game) && game.ValueKind == JsonValueKind.String && game.GetString() == "steambirds-revive" &&
                root.TryGetProperty("instance", out JsonElement instance) && instance.ValueKind == JsonValueKind.String)
                return (true, instance.GetString());
            return (true, null);
        }
        catch (JsonException)
        {
            return (true, null);
        }
        catch (HttpRequestException e) when (e.StatusCode != null)
        {
            return (true, null);
        }
        catch (Exception) when (!cancel.IsCancellationRequested)
        {
            return (false, null);
        }
    }

    // Three tries: a UDP datagram may get lost.
    private static async Task<PortState> AskUdpAsync(IPAddress address, int port, string instance, CancellationToken cancel)
    {
        string token = Guid.NewGuid().ToString("N").Substring(0, 16);
        byte[] question = PortProbe.Datagram(PortProbe.Question(token));
        var target = new IPEndPoint(address, port);
        using var socket = new UdpClient(new IPEndPoint(IPAddress.Any, 0));

        for (int attempt = 0; attempt < 3; attempt++)
        {
            using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel);
            wait.CancelAfter(attempt < 2 ? 600 : 1300);
            try
            {
                await socket.SendAsync(question, question.Length, target);
                while (true)
                {
                    UdpReceiveResult answer = await socket.ReceiveAsync(wait.Token);
                    string? from = PortProbe.InstanceOf(PortProbe.TextOf(answer.Buffer), token);
                    if (from != null) return from == instance ? PortState.Open : PortState.Elsewhere;
                }
            }
            catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
            {
            }
            catch (SocketException)
            {
                // "Port unreachable" from the other side, or no route.
            }
        }
        return PortState.NoAnswer;
    }

    // Local address of the default route. Connecting a UDP socket sends nothing; 192.0.2.1 is reserved for documentation.
    private static IPAddress DefaultRouteAddress()
    {
        try
        {
            using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, ProtocolType.Udp);
            socket.Connect(IPAddress.Parse("192.0.2.1"), 9);
            return socket.LocalEndPoint is IPEndPoint local ? local.Address : IPAddress.None;
        }
        catch (SocketException)
        {
            return IPAddress.None;
        }
    }
}
