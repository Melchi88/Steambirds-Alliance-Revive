using System.Net;
using System.Net.Sockets;
using System.Text.Json;

// Program (part): the HTTP (Ozy) side: login, session, client uploads and the server info for the launchers.

public static partial class Program
{
    static string? JsonText(JsonElement root, string name) =>
        root.ValueKind == JsonValueKind.Object && root.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    // Address of this server as the player's game knows it: the host of the OZY_URL it used (typed IP, found in the search
    // or "localhost"). It is the one that goes in the login "procs" and in every server switch.
    static IPAddress ServerAddressForClient(HttpContext ctx)
    {
        string host = ctx.Request.Host.Host.Trim('[', ']');
        if (IPAddress.TryParse(host, out IPAddress? ip))
        {
            ip = PlayerSessions.Normalize(ip);
            if (ip.AddressFamily == AddressFamily.InterNetwork && !ip.Equals(IPAddress.Any)) return ip;
            if (IPAddress.IsLoopback(ip)) return IPAddress.Loopback;
        }
        else if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase))
        {
            return IPAddress.Loopback;
        }
        else if (host.Length > 0)
        {
            try
            {
                IPAddress? resolved = Dns.GetHostAddresses(host).FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork);
                if (resolved != null) return resolved;
            }
            catch
            {
            }
        }
        IPAddress? local = ctx.Connection.LocalIpAddress;
        if (local != null)
        {
            local = PlayerSessions.Normalize(local);
            if (local.AddressFamily == AddressFamily.InterNetwork && !local.Equals(IPAddress.Any)) return local;
        }
        IPAddress? client = ctx.Connection.RemoteIpAddress;
        return client != null ? PlayerSessions.LocalAddressToward(client) : IPAddress.Loopback;
    }

    // Ozy account answer: the Nexus procs point to the address the game used to reach them. One proc per Nexus (Several Nexus,
    // Network\NexusRooms.cs); the game lists them in "Teleport to other Nexus" and asks to pick one when it logs in without -connecttolocal.
    static object AccountResponse(PlayerSession session)
    {
        string address = session.ServerAddress.ToString();
        object[] procs = Enumerable.Range(0, NexusRooms.Count).Select(i => (object)new
        {
            ips = new[] { address },
            port = NexusRooms.Port(i),
            procid = NexusRooms.ProcId(i),
            role = "Nexus",
            scenario = "",
            meta = "",
            region = "UN.UN",
            procname = NexusRooms.Name(i),
            started_by = "",
            players_connected = NexusRooms.PlayersShown(i),
            players_family = -1,
            players_max = NexusRooms.Capacity,
            is_closing = false,
            is_ready = true,
            protocol_version = ProtocolVersion,
            peerid = NexusRooms.HostId(i).ToString("X")      // the client reads it as hexadecimal (PeerId.FromString)
        }).ToArray();
        return new
        {
            username = session.Name,
            userid = session.Account.IdText,
            sessid = session.Ticket,
            procs
        };
    }

    // An error answer of the Ozy API: {"errors": [...]} with a status code (the game reads the codes, e.g. "password_wrong").
    sealed record HttpError(int Status, string[] Errors)
    {
        public object Body => new { errors = Errors };
    }

    // Session of a logged in account: the login log line and the Ozy answer.
    static object StartSession(HttpContext ctx, Accounts.Account account, string name, string how, string? launcherName, string note)
    {
        try
        {
            PrepareAccount(account);
        }
        catch (InvalidDataException e)
        {
            Log("LOGIN", $"{name} refused: {e.Message}");
            return new HttpError(500, new[] { "account_unreadable" });
        }
        IPAddress? client = ctx.Connection.RemoteIpAddress is IPAddress remote ? PlayerSessions.Normalize(remote) : null;
        bool fromThisPc = PlayerSessions.IsThisPc(client);
        IPAddress serverAddress = ServerAddressForClient(ctx);
        PlayerSession session = PlayerSessions.Create(account, name, serverAddress, client);
        Log("LOGIN", $"{name} ({how}{(fromThisPc ? ", this PC" : ", from " + client)}) -> account {account.Key}" +
            $"{(note.Length > 0 ? " (" + note + ")" : "")}, Nexus at {serverAddress}:{NexusPort}" +
            $"{(launcherName != null ? ", launcher name" : "")}");
        return AccountResponse(session);
    }

    // POST /ozy/user/login: who the player is (Steam ID from the ticket), their account, their name and a new session.
    // A username and password with no Steam ticket (the game opened without Steam, or -loginas / -password) log in to
    // that account whether or not network.json "passwordLogin" is on. With the switch on, a Steam ID that has no
    // account yet gets "user_missing": the game opens its register screen and calls /ozy/user/create.
    static object Join(HttpContext ctx, string body, string? launcherName)
    {
        string? steamTicket = null, guid = null, bodyUser = null, bodyPassword = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            steamTicket = JsonText(doc.RootElement, "steam_ticket");
            guid = JsonText(doc.RootElement, "session_guid");
            bodyUser = JsonText(doc.RootElement, "username");
            bodyPassword = JsonText(doc.RootElement, "password");
        }
        catch
        {
            // Empty or invalid body: account by IP.
        }

        IPAddress? client = ctx.Connection.RemoteIpAddress is IPAddress remote ? PlayerSessions.Normalize(remote) : null;

        if (string.IsNullOrWhiteSpace(steamTicket) && !string.IsNullOrEmpty(bodyUser) && bodyPassword != null)
        {
            Accounts.Account? known = AccountLogins.Login(bodyUser, bodyPassword, out string? loginError);
            if (known == null)
            {
                Log("LOGIN", $"login of '{bodyUser}' from {client} refused: {loginError}");
                return new HttpError(400, new[] { loginError ?? "user_missing" });
            }
            return StartSession(ctx, known, known.SavedName.Length > 0 ? known.SavedName : bodyUser, "username and password", launcherName, "");
        }
        if (AccountLogins.Enabled && !AccountLogins.SteamAccountExists(steamTicket))
        {
            Log("LOGIN", $"Steam player from {client} has no account yet: the game opens its register screen (passwordLogin)");
            return new HttpError(400, new[] { "user_missing" });
        }

        var (key, steamId, how) = SteamTicket.AccountKey(steamTicket, guid, client?.ToString());
        string name = PlayerNamePath.Clean(launcherName ?? bodyUser);

        Accounts.Account account;
        string note;
        try
        {
            account = Accounts.GetOrCreate(key, name, steamId, out note);
        }
        catch (InvalidDataException e)
        {
            Log("LOGIN", $"login from {client} refused: {e.Message}");
            return new HttpError(500, new[] { "account_unreadable" });
        }
        if (name.Length == 0)
        {
            // No name in the launcher (game opened from outside): the name saved in the account, or "Pilot" + the end of the Steam ID.
            name = account.SavedName.Length > 0 ? account.SavedName
                : "Pilot " + (steamId != null && steamId.Length >= 4 ? steamId.Substring(steamId.Length - 4) : key.Substring(Math.Max(0, key.Length - 4)));
            try
            {
                Accounts.GetOrCreate(key, name, steamId, out _);
            }
            catch (InvalidDataException e)
            {
                Log("LOGIN", $"login from {client} refused: {e.Message}");
                return new HttpError(500, new[] { "account_unreadable" });
            }
        }
        return StartSession(ctx, account, name, how, launcherName, note);
    }

    // POST /ozy/user/create: the register screen of the game (username, e-mail, password, Steam ticket).
    // A game opened without Steam registers here even when passwordLogin is off. Without a username and a
    // password, and with the switch off, the old path stays (Steam ticket, or an account of the PC).
    static object CreateUser(HttpContext ctx, string body, string? launcherName)
    {
        string? username = null, password = null, email = null, steamTicket = null, guid = null;
        bool parsed = false;
        try
        {
            using var doc = JsonDocument.Parse(body);
            username = JsonText(doc.RootElement, "username");
            password = JsonText(doc.RootElement, "password");
            email = JsonText(doc.RootElement, "email");
            steamTicket = JsonText(doc.RootElement, "steam_ticket");
            if (doc.RootElement.TryGetProperty("session_guids", out var guids) && guids.ValueKind == JsonValueKind.Array && guids.GetArrayLength() > 0)
                guid = guids[0].ToString();
            parsed = true;
        }
        catch
        {
            // Invalid JSON: the error below, unless passwordLogin is off and this was not a register.
        }
        if (!parsed || string.IsNullOrEmpty(username) || password == null)
        {
            if (!AccountLogins.Enabled) return Join(ctx, body, launcherName);
            return new HttpError(400, new[] { "InvalidParams" });
        }
        IPAddress? client = ctx.Connection.RemoteIpAddress is IPAddress remote ? PlayerSessions.Normalize(remote) : null;
        Accounts.Account? account = AccountLogins.Create(username, password, email, steamTicket, guid, client?.ToString(), out string? error, out string how);
        if (account == null)
        {
            Log("LOGIN", $"register of '{username}' from {client} refused: {error}");
            return new HttpError(400, new[] { error ?? "InvalidParams" });
        }
        Log("LOGIN", $"new account '{username}' registered in the game ({how})");
        return StartSession(ctx, account, PlayerNamePath.Clean(username), "registered (" + how + ")", launcherName, "new account");
    }

    // POST /ozy/user/change: new password for the account of the X-Session header.
    static object ChangePassword(HttpContext ctx, string body)
    {
        PlayerSession? session = PlayerSessions.ByTicket(ctx.Request.Headers["X-Session"].ToString());
        string? oldPassword = null, newPassword = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            oldPassword = JsonText(doc.RootElement, "old_password");
            newPassword = JsonText(doc.RootElement, "new_password");
        }
        catch
        {
            return new HttpError(400, new[] { "InvalidParams" });
        }
        if (session == null || !AccountLogins.Has(session.Account.Key)) return new HttpError(400, new[] { "user_missing" });
        if (!AccountLogins.Verify(session.Account.Key, oldPassword)) return new HttpError(400, new[] { "password_wrong" });
        string? problem = AccountLogins.CheckPassword(newPassword);
        if (problem != null) return new HttpError(400, new[] { problem });
        AccountLogins.SetPassword(session.Account.Key, newPassword!);
        Log("LOGIN", $"{session.Name} changed their password");
        return new { };
    }

    static object ResetRequest(string body)
    {
        string? who = null;
        try
        {
            using var doc = JsonDocument.Parse(body);
            who = JsonText(doc.RootElement, "username") ?? JsonText(doc.RootElement, "email");
        }
        catch
        {
        }
        Log("LOGIN", $"a player asked to reset the password of '{who}': the host does it with /passwd NAME NEW_PASSWORD in the game chat");
        return new { };
    }

    // /ozy/user/self and /ozy/user/queue_check: the account of the X-Session header's session (or the last login of the same IP).
    static object SessionAccount(HttpContext ctx, string body, string? launcherName)
    {
        string ticket = ctx.Request.Headers["X-Session"].ToString();
        IPAddress? client = ctx.Connection.RemoteIpAddress is IPAddress remote ? PlayerSessions.Normalize(remote) : null;
        PlayerSession? session = PlayerSessions.ByTicket(ticket) ?? PlayerSessions.LatestFrom(client);
        return session != null ? AccountResponse(session) : Join(ctx, body, launcherName);
    }

    // Server info for the launchers (GET /revive/info and the answer of the server search).
    static Dictionary<string, object?> ServerInfo()
    {
        ServerNetworkSettings network = ServerNetworkSettingsFile.Current;
        List<string> names = PlayerSessions.OnlineNames();
        return new Dictionary<string, object?>
        {
            ["game"] = "steambirds-revive",
            ["infoVersion"] = 2,
            // This run of the server: the launcher's router port test checks that the answer through the public address is ours.
            ["instance"] = ServerNetworkSettingsFile.InstanceId,
            ["name"] = network.ServerName,
            ["build"] = BuildVersion,
            ["protocol"] = ProtocolVersion,
            ["players"] = names.Count,
            ["maxPlayers"] = Math.Max(1, network.MaxPlayers),
            ["playerNames"] = names,
            ["playerDetails"] = PlayerStatus.Describe(),
            ["httpPort"] = HttpPort,
            ["nexusPort"] = NexusPort,
            ["nexusCount"] = NexusRooms.Count,
            ["openToOtherPcs"] = ServerNetworkSettingsFile.OpenToOtherPcs,
            ["acceptsPlayerName"] = true,
            ["accountsPerPlayer"] = true,
            ["deathClips"] = DeathClips.Accepting,
            // Nexus combat (Network\NexusCombat.cs): the Quieter plugin reads it to let its game shoot and use skills in the Nexus.
            ["nexusCombat"] = network.NexusCombat,
            // The squads' nerf of the stronger pilots (Social\SquadRules.cs): the plugin turns the client's shouldNerfByTier on when it is true.
            ["squadNerf"] = SquadRules.NerfWanted
        };
    }

    // Slot for a client upload: the file name joins the kind (errorlog, bug, death) and the time.
    const string UploadPrefix = "/ozy/user_uploads/put/";
    const string UploadsFolder = "client-uploads";
    static object UploadSlot(HttpContext ctx, string body)
    {
        var type = "upload";
        try
        {
            using var doc = JsonDocument.Parse(body);
            if (doc.RootElement.TryGetProperty("path", out var p) && p.GetString() is { Length: > 0 } s) type = s;
        }
        catch { }
        type = new string(type.Where(char.IsLetterOrDigit).ToArray());
        if (type.Length == 0) type = "upload";
        var id = $"{type}{DateTime.Now:yyyyMMddHHmmss}{Random.Shared.Next(1000, 9999)}";
        // The same address the game used to reach it (another PC does not reach the server's localhost).
        var baseUrl = $"http://{ctx.Request.Host}";
        return new
        {
            upload_url = $"{baseUrl}{UploadPrefix}{id}",
            finish_url = $"{baseUrl}/ozy/user_uploads/finish/{id}",
            download_url = $"{baseUrl}/{UploadsFolder}/{id}",
            uploadid = id
        };
    }
    // Upload slot made by the server for ClientCaptureScreen: the player's game PUTs the picture to UploadUrl, which lands in client-uploads.
    // The address is the one the player's game used to reach this server.
    internal static (string Id, string UploadUrl, string FinishUrl) NewCaptureSlot(IPAddress address, string kind, string who)
    {
        string clean = new string(who.Where(char.IsLetterOrDigit).ToArray());
        var id = $"{kind}{clean}{DateTime.Now:yyyyMMddHHmmss}{Random.Shared.Next(100, 999)}";
        var baseUrl = $"http://{address}:{HttpPort}";
        return (id, $"{baseUrl}{UploadPrefix}{id}", $"{baseUrl}/ozy/user_uploads/finish/{id}");
    }
    static string UploadExtension(string? mimeType) => (mimeType ?? "") switch
    {
        var t when t.StartsWith("image/gif") => ".gif",
        var t when t.StartsWith("image/png") => ".png",
        var t when t.StartsWith("image/jpeg") => ".jpg",
        _ => ".txt"
    };

    // The HTTP (Ozy) API: login, session, uploads and the launcher's server info.
    private static void MapHttp(WebApplication app)
    {
        app.MapFallback(async ctx =>
        {
            var req = ctx.Request;

            // Player name chosen in the launcher: OZY_URL = http://<ip>:<port>/n/<name in hex>/ozy (Network/PlayerNamePath).
            var httpPath = PlayerNamePath.Split(req.Path.Value ?? "", out string? launcherName);

            // Client uploads (the error log the game sends by itself when something breaks, and the bug/death
            // GIFs): the client asks for a slot at /ozy/user_uploads/upload, PUTs the file to the
            // upload_url and then POSTs to the finish_url. Without a valid URL "Curl error 3: malformed" showed up.
            // The file goes to the client-uploads folder, without passing through the server log.
            if (httpPath.StartsWith(UploadPrefix))
            {
                var name = new string(httpPath.Substring(UploadPrefix.Length).Where(char.IsLetterOrDigit).ToArray());
                if (name.Length == 0) name = "upload";
                Directory.CreateDirectory(UploadsFolder);
                var destination = Path.Combine(UploadsFolder, name + UploadExtension(req.ContentType));
                await using (var fileName = File.Create(destination)) await req.Body.CopyToAsync(fileName);
                Log("HTTP", $"client upload saved at {Path.GetFullPath(destination)} ({new FileInfo(destination).Length} bytes)");
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync("{}");
                return;
            }

            // Server info for the launcher (Connect by IP and the server list); the Quieter plugin asks it under /ozy, like its other calls.
            if (httpPath == "/revive/info" || httpPath == "/ozy/revive/info")
            {
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(ServerInfo()));
                return;
            }

            // The GIF of a player's death, sent by the game of a player on another PC (Admin\DeathClips.cs): matched to the death the server saw.
            if (httpPath == DeathClips.Route)
            {
                (int status, object answer) = await DeathClips.ReceiveAsync(ctx);
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(answer));
                return;
            }

            // Abuse report of the game (friend list > Report), sent by the Quieter plugin: written in abuse-reports.txt (Admin\AbuseReports.cs).
            if (httpPath == AbuseReports.Route)
            {
                (int status, object answer) = await AbuseReports.ReceiveAsync(ctx, Log);
                ctx.Response.StatusCode = status;
                ctx.Response.ContentType = "application/json";
                await ctx.Response.WriteAsync(JsonSerializer.Serialize(answer));
                return;
            }

            using var reader = new StreamReader(req.Body);
            var body = await reader.ReadToEndAsync();
            // Tickets and passwords come out redacted in the log.
            Log("HTTP", $"{req.Method} {httpPath}{req.QueryString} from {ctx.Connection.RemoteIpAddress} body={MessageLog.Redact(body)}");

            object response = httpPath switch
            {
                "/ozy/maintenance_info" => new { is_active = false, is_planned = false, timestamp_planned = 0, message = "" },
                "/ozy/alive" => new { ok = true },
                "/ozy/user/login" => Join(ctx, body, launcherName),
                "/ozy/user/self" or "/ozy/user/queue_check" => SessionAccount(ctx, body, launcherName),
                "/ozy/user/create" => CreateUser(ctx, body, launcherName),
                "/ozy/user/change" => ChangePassword(ctx, body),
                // No e-mail server: the host resets a password with the chat command /passwd.
                "/ozy/user/reset_request" => ResetRequest(body),
                "/ozy/activation/change_email" or "/ozy/activation/resend" => new { },
                // The original server told the game where its message broker (RabbitMQ) was; the game never calls it (Ozy/MsgInterfaceConfig).
                "/ozy/msg_interface_config" => new { hostname = "", username = "", password = "", port = 0, virtualhost = "", msg_and_queue_timeout = 30 },
                "/ozy/user_uploads/upload" => UploadSlot(ctx, body),
                _ => new { }
            };

            ctx.Response.ContentType = "application/json";
            if (response is HttpError failed)
            {
                ctx.Response.StatusCode = failed.Status;
                response = failed.Body;
            }
            await ctx.Response.WriteAsync(JsonSerializer.Serialize(response));
        });
    }
}
