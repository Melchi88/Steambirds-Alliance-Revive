using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace SteambirdsLauncher.Core;

// Asks the router of this PC, over UPnP (Internet Gateway Device), which address it has on the outside: the public IP,
// without asking any service on the internet. Only reads: nothing is opened or changed in the router, and only addresses
// of the local network are spoken to.
public static class UpnpGateway
{
    private static readonly IPEndPoint Ssdp = new IPEndPoint(IPAddress.Parse("239.255.255.250"), 1900);

    private static readonly string[] SearchTargets =
    {
        "urn:schemas-upnp-org:device:InternetGatewayDevice:1",
        "urn:schemas-upnp-org:device:InternetGatewayDevice:2"
    };

    // The outside address the router of "network" reports, or null when no router there answers.
    public static async Task<IPAddress?> ExternalAddressAsync(LocalNetwork network, CancellationToken cancel)
    {
        using var handler = new SocketsHttpHandler { UseProxy = false, AllowAutoRedirect = false };
        using var http = new HttpClient(handler) { Timeout = TimeSpan.FromSeconds(4), MaxResponseContentBufferSize = 512 * 1024 };

        foreach (Uri description in await DiscoverAsync(network, cancel))
        {
            try
            {
                string xml = await http.GetStringAsync(description, cancel);
                foreach ((Uri control, string service) in Services(xml, description, network))
                {
                    IPAddress? address = await AskAsync(http, control, service, cancel);
                    if (address != null) return address;
                }
            }
            catch (Exception) when (!cancel.IsCancellationRequested)
            {
                // A device that does not answer well: try the next one.
            }
        }
        return null;
    }

    // SSDP: the addresses of the descriptions of the gateways that answer on this network.
    private static async Task<List<Uri>> DiscoverAsync(LocalNetwork network, CancellationToken cancel)
    {
        var found = new List<Uri>();
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        try
        {
            using var socket = new UdpClient(new IPEndPoint(network.Address, 0));
            foreach (string target in SearchTargets)
            {
                byte[] question = Encoding.ASCII.GetBytes(
                    "M-SEARCH * HTTP/1.1\r\nHOST: 239.255.255.250:1900\r\nMAN: \"ssdp:discover\"\r\nMX: 1\r\nST: " + target + "\r\n\r\n");
                await socket.SendAsync(question, question.Length, Ssdp);
            }

            timeout.CancelAfter(2500);
            while (true)
            {
                UdpReceiveResult answer = await socket.ReceiveAsync(timeout.Token);
                Uri? description = Location(Encoding.ASCII.GetString(answer.Buffer));
                if (description == null || !IsOn(description, network) || found.Contains(description)) continue;
                found.Add(description);
                // One router is enough: a short wait for its other answers, then go on.
                timeout.CancelAfter(300);
            }
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
        }
        catch (SocketException)
        {
        }
        return found;
    }

    private static Uri? Location(string answer)
    {
        foreach (string line in answer.Split('\n'))
        {
            if (!line.StartsWith("LOCATION:", StringComparison.OrdinalIgnoreCase)) continue;
            return Uri.TryCreate(line.Substring("LOCATION:".Length).Trim(), UriKind.Absolute, out Uri? uri) ? uri : null;
        }
        return null;
    }

    // Plain HTTP on an address of this network: an answer must not send the launcher anywhere else.
    private static bool IsOn(Uri uri, LocalNetwork network) =>
        uri.Scheme == Uri.UriSchemeHttp && IPAddress.TryParse(uri.Host, out IPAddress? ip) && network.Contains(ip);

    // The WAN connection services of the description, with the address each one is controlled at.
    private static List<(Uri Control, string Service)> Services(string xml, Uri description, LocalNetwork network)
    {
        var result = new List<(Uri, string)>();
        XDocument document = Parse(xml);
        Uri baseUri = description;
        string? declared = document.Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "URLBase")?.Value.Trim();
        if (!string.IsNullOrEmpty(declared) && Uri.TryCreate(declared, UriKind.Absolute, out Uri? other)) baseUri = other;

        foreach (XElement service in document.Descendants().Where(e => e.Name.LocalName == "service"))
        {
            string type = service.Elements().FirstOrDefault(e => e.Name.LocalName == "serviceType")?.Value.Trim() ?? "";
            string path = service.Elements().FirstOrDefault(e => e.Name.LocalName == "controlURL")?.Value.Trim() ?? "";
            if (path.Length == 0 || !(type.Contains(":WANIPConnection:") || type.Contains(":WANPPPConnection:"))) continue;
            if (Uri.TryCreate(baseUri, path, out Uri? control) && IsOn(control, network)) result.Add((control, type));
        }
        return result;
    }

    private static async Task<IPAddress?> AskAsync(HttpClient http, Uri control, string service, CancellationToken cancel)
    {
        string body = "<?xml version=\"1.0\"?>" +
                      "<s:Envelope xmlns:s=\"http://schemas.xmlsoap.org/soap/envelope/\" s:encodingStyle=\"http://schemas.xmlsoap.org/soap/encoding/\">" +
                      "<s:Body><u:GetExternalIPAddress xmlns:u=\"" + System.Security.SecurityElement.Escape(service) + "\"/></s:Body></s:Envelope>";
        using var request = new HttpRequestMessage(HttpMethod.Post, control) { Content = new StringContent(body, Encoding.UTF8, "text/xml") };
        request.Headers.TryAddWithoutValidation("SOAPAction", "\"" + service + "#GetExternalIPAddress\"");

        using HttpResponseMessage response = await http.SendAsync(request, cancel);
        if (!response.IsSuccessStatusCode) return null;
        XDocument document = Parse(await response.Content.ReadAsStringAsync(cancel));
        string? value = document.Descendants().FirstOrDefault(e => e.Name.LocalName == "NewExternalIPAddress")?.Value.Trim();
        // 0.0.0.0 or empty: this connection of the router is not the one in use.
        return IPAddress.TryParse(value, out IPAddress? address) && address.AddressFamily == AddressFamily.InterNetwork && !address.Equals(IPAddress.Any)
            ? address
            : null;
    }

    private static XDocument Parse(string xml)
    {
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        using XmlReader reader = XmlReader.Create(new StringReader(xml.TrimStart('\uFEFF', ' ', '\r', '\n')), settings);
        return XDocument.Load(reader);
    }
}
