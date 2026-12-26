using System.Text;

namespace SteambirdsShared;

// The router port test of Server > Network and multiplayer (launcher: Core\PortTest.cs): the launcher sends one datagram to a
// UDP port of the server through the router's public address, and the server answers it. The datagram has the shape of a
// Lidgren "unconnected" message, so the game servers receive it without any connection; the server search reads it too.
public static class PortProbe
{
    private const string Request = "SBPORT?1 ";
    private const string Response = "SBPORT!1 ";

    // Lidgren header: message type (0 = unconnected), two bytes of sequence and fragment, payload length in bits.
    private const int HeaderBytes = 5;
    private const int MaxBytes = 128;

    public static string Question(string token) => Request + token;

    // The server's answer to "text", or null when it is not a port test. "instance" names this run of the server, so the
    // launcher tells it apart from a server of another PC that the router sends the port to.
    public static string? Answer(string? text, string instance)
    {
        if (text == null || !text.StartsWith(Request, StringComparison.Ordinal)) return null;
        string token = text.Substring(Request.Length);
        if (token.Length == 0 || token.Length > 32 || !token.All(char.IsLetterOrDigit)) return null;
        return Response + token + " " + instance;
    }

    // The instance in an answer to the question with "token", or null when "text" is something else.
    public static string? InstanceOf(string? text, string token)
    {
        string start = Response + token + " ";
        return text != null && text.StartsWith(start, StringComparison.Ordinal) ? text.Substring(start.Length) : null;
    }

    public static byte[] Datagram(string text)
    {
        byte[] payload = Encoding.ASCII.GetBytes(text);
        var data = new byte[HeaderBytes + payload.Length];
        int bits = payload.Length * 8;
        data[3] = (byte)bits;
        data[4] = (byte)(bits >> 8);
        payload.CopyTo(data, HeaderBytes);
        return data;
    }

    // The text of a datagram made by Datagram (or by Lidgren's SendUnconnectedMessage), or null.
    public static string? TextOf(byte[] datagram)
    {
        if (datagram.Length <= HeaderBytes || datagram.Length > MaxBytes || datagram[0] != 0) return null;
        return Encoding.ASCII.GetString(datagram, HeaderBytes, datagram.Length - HeaderBytes);
    }
}
