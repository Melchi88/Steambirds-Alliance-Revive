using System.Net;
using SteambirdsLauncher.Core;

namespace SteambirdsLauncher.UI;

// NetworkPage (part): the "Router ports" line of the checklist in "How other players join". It asks the router for the public
// address and tries every port of the server through it (Core\PortTest.cs), by itself whenever the server or its ports change
// while the page is on screen. The address joins the ones to share once every required port is open. The line holds a short
// status and a tag per port; what to do about it is in its "?", so the card stays low enough for a small window.
internal sealed partial class NetworkPage
{
    private readonly CancellationTokenSource internetCancel = new CancellationTokenSource();
    private CheckRow portsRow = null!;
    private HelpButton internetHelp = null!;
    private FlowLayoutPanel internetPorts = null!;
    private ThemedButton internetTest = null!;
    private ThemedButton internetCopy = null!;
    private PortTestResult? internet;
    private string internetKey = "";
    private string shownPorts = "";
    private bool testingInternet;

    private CheckRow BuildInternetRow()
    {
        portsRow = new CheckRow(L.T("Router ports"));
        internetHelp = Ui.Help(InternetHelpText(null), L.T("Router ports"));
        internetHelp.Margin = new Padding(4, LogicalToDeviceUnits(2), 3, 0);
        portsRow.AddToTitle(internetHelp);
        internetCopy = CopyButton(L.T("Copy the public IP"), () => internet?.PublicAddress?.ToString() ?? "");
        internetCopy.Visible = false;
        internetTest = Ui.Button(L.T("Test again"), async (_, _) => await TestInternetAsync());
        portsRow.Actions.Controls.Add(internetCopy);
        portsRow.Actions.Controls.Add(internetTest);
        internetPorts = portsRow.AddUnder(Ui.WrapFlow());
        return portsRow;
    }

    // The address the tiles show for the internet: only when players can reach the server through it.
    private IPAddress? OpenPublicAddress => internet is { State: InternetState.Open or InternetState.Direct } ? internet.PublicAddress : null;

    // Why the tiles have no address for the internet yet, in a few words.
    private string PublicAddressMissing()
    {
        if (testingInternet) return L.T("testing the ports...");
        return internet?.State switch
        {
            InternetState.NoServer => L.T("start the server"),
            InternetState.BehindNat => L.T("CGNAT or second router"),
            _ => L.T("ports not open yet")
        };
    }

    private void RefreshInternet(ServerNetworkFile file)
    {
        if (!file.AllowOtherPlayers)
        {
            internet = null;
            internetKey = "";
            internetTest.Enabled = false;
            internetCopy.Visible = false;
            internetHelp.HelpText = InternetHelpText(null);
            ShowPorts(new List<PortCheck>());
            portsRow.Set(RowState.Off, L.T("not tested: only this PC can join"), TextRole.Muted);
            return;
        }
        ServerState state = context.Server.State;
        if (testingInternet || state == ServerState.Starting || state == ServerState.Stopping) return;
        if (InternetKey(file) != internetKey) _ = TestInternetAsync();
    }

    // What makes an earlier result stale: the ports, and whether a server is answering on them.
    private string InternetKey(ServerNetworkFile file) =>
        file.PortsDescription + "|" + context.Server.StartedAt + "|" + NetworkCheck.IsTcpListening(file.HttpPort);

    private async Task TestInternetAsync()
    {
        if (testingInternet) return;
        testingInternet = true;
        ServerNetworkFile file = ServerNetworkFile.Read();
        internetKey = InternetKey(file);
        bool started = context.Server.State == ServerState.Running;
        CancellationToken cancel = internetCancel.Token;
        // Not disabled while it runs (a second click does nothing): a disabled button passes the focus on and the page would
        // scroll after it.
        internetTest.Enabled = true;
        // The tags of the last test stay while the next one runs, so the card does not jump.
        if (internetPorts.Controls.Count == 0) ShowPorts(PortTest.Ports(file));
        portsRow.Set(RowState.Busy, L.T("testing the router ports..."), TextRole.Muted);
        RefreshState();

        PortTestResult? result = null;
        string error = "";
        try
        {
            result = await Task.Run(() => PortTest.RunAsync(file, started, cancel), cancel);
        }
        catch (OperationCanceledException) when (cancel.IsCancellationRequested)
        {
        }
        catch (Exception e)
        {
            error = e.Message;
        }
        testingInternet = false;
        if (IsDisposed || cancel.IsCancellationRequested) return;

        internet = result;
        ShowPortTest(file, result, error);
        RefreshState();
    }

    private void ShowPortTest(ServerNetworkFile file, PortTestResult? result, string error)
    {
        internetHelp.HelpText = InternetHelpText(result);
        internetCopy.Visible = result?.PublicAddress != null && result.State is not (InternetState.Open or InternetState.Direct);
        // Without a test of each port, they are listed all the same: they are what the router has to forward.
        ShowPorts(result is { Ports.Count: > 0 } ? result.Ports : PortTest.Ports(file));
        if (result == null)
        {
            portsRow.Set(RowState.Unknown, L.F("the test failed: {0}", error), TextRole.Warn);
            portsRow.Refit();
            return;
        }

        (RowState state, string text) = result.State switch
        {
            InternetState.Open => (RowState.Ok, L.T("open: players can join over the internet with the address above")),
            InternetState.Direct => (RowState.Ok, L.T("this PC has the public IP itself: only the firewall matters")),
            InternetState.Closed => (RowState.Bad, L.F("closed ports (✗): forward them to {0} · public IP {1}", result.LocalAddress!, result.PublicAddress!)),
            InternetState.Unconfirmed => (RowState.Unknown, L.F("not confirmed: nothing came back through {0}", result.PublicAddress!)),
            InternetState.Elsewhere => (RowState.Warn, L.F("another program or PC answers on {0} (!)", result.PublicAddress!)),
            InternetState.BehindNat => (RowState.Warn, L.F("behind CGNAT or a second router ({0}): forwarding is not enough", result.RouterSide!)),
            InternetState.RouterSilent => (RowState.Unknown, L.T("public IP unknown: the router does not answer UPnP")),
            InternetState.NoServer => (RowState.Off, L.T("start the server to test the router ports")),
            InternetState.OldServer => (RowState.Warn, L.T("the running server cannot be tested: restart it")),
            _ => (RowState.Off, L.T("no router found on this PC"))
        };
        portsRow.Set(state, text, state is RowState.Ok or RowState.Off ? TextRole.Muted : TextRole.Warn);
        portsRow.Refit();
    }

    // The "?" of the line: what the test does, then what the result asks of the host.
    private static string InternetHelpText(PortTestResult? result)
    {
        string about = L.T("The router is asked for your public IP (UPnP) and every port of the server is tried through that IP. Nothing outside your network is asked, and nothing in the router is changed.");
        string advice = result?.State switch
        {
            InternetState.Closed => L.F("In your router, forward each port marked ✗ to {0} (this PC), with the same number and protocol (TCP or UDP), and allow the server in the Windows Firewall. Then press **Test again**.", result.LocalAddress!),
            InternetState.Unconfirmed => L.F("Either the ports are not forwarded to {0} (this PC) or the Windows Firewall blocks them, or the router does not let this PC reach its own public IP (\"NAT loopback\"). In that last case only a friend trying to join can tell.", result.LocalAddress!),
            InternetState.Elsewhere => L.F("The router sends the ports marked ! somewhere else. Forward them to {0} (this PC).", result.LocalAddress!),
            InternetState.BehindNat => L.T("The router's outside address is not a public one: your provider (CGNAT) or a second router is in front of it. Use Radmin VPN or Hamachi, or ask the provider for a public IP."),
            InternetState.RouterSilent => L.T("Without UPnP the public IP cannot be read without asking a website. Turn UPnP on in the router, or look the IP up in the router's page."),
            _ => ""
        };
        return advice.Length == 0 ? about : advice + "\n" + about;
    }

    // One tag per port, "✓  UDP 1111": short, so they fit in a line or two; what the port is for is its tooltip.
    private void ShowPorts(List<PortCheck> ports)
    {
        string key = string.Join(",", ports.Select(p => p.Tcp + ":" + p.Port + ":" + p.State + ":" + p.Optional));
        if (key == shownPorts) return;
        shownPorts = key;

        internetPorts.SuspendLayout();
        foreach (Control old in internetPorts.Controls.Cast<Control>().ToList()) old.Dispose();
        internetPorts.Controls.Clear();
        bool tested = ports.Any(p => p.State != PortState.NoAnswer);
        foreach (PortCheck port in ports)
        {
            (string mark, TextRole role) = port.State switch
            {
                PortState.Open => ("✓", TextRole.Good),
                PortState.Closed => ("✗", port.Optional ? TextRole.Muted : TextRole.Bad),
                PortState.Elsewhere => ("!", TextRole.Warn),
                _ => (tested || internet?.State == InternetState.Unconfirmed ? "?" : "", TextRole.Muted)
            };
            string text = (port.Tcp ? "TCP " : "UDP ") + port.Port;
            if (port.Optional) text += " " + L.T("(optional)");
            var chip = new MarkChip(mark, text, role);
            context.ToolTip.SetToolTip(chip, port.Name);
            internetPorts.Controls.Add(chip);
        }
        internetPorts.ResumeLayout(true);
        portsRow.Refit();
    }
}
