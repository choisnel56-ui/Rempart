using System.Buffers.Binary;
using System.Collections.Concurrent;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Text;

namespace Rempart;

/// <summary>
/// Résolution DNS chiffrée (DNS-over-HTTPS, RFC 8484) auprès d'AdGuard DNS.
/// Le serveur par défaut d'AdGuard bloque aussi publicités, traqueurs et hameçonnage dès le DNS.
/// </summary>
public sealed class DohResolver
{
    public const string ProviderName = "AdGuard DNS";
    const string Endpoint = "https://dns.adguard-dns.com/dns-query";
    // Adresses fixes d'AdGuard : pas besoin du DNS de la box pour trouver le serveur DNS.
    static readonly IPAddress[] Bootstrap = { IPAddress.Parse("94.140.14.14"), IPAddress.Parse("94.140.15.15") };

    readonly HttpClient _http;
    readonly ConcurrentDictionary<string, (IPAddress[] Addresses, DateTime Expires)> _cache = new(StringComparer.OrdinalIgnoreCase);

    public DohResolver()
    {
        var handler = new SocketsHttpHandler
        {
            ConnectCallback = async (_, ct) =>
            {
                Exception? last = null;
                foreach (var ip in Bootstrap)
                {
                    var socket = new Socket(SocketType.Stream, ProtocolType.Tcp) { NoDelay = true };
                    try
                    {
                        await socket.ConnectAsync(ip, 443, ct);
                        return new NetworkStream(socket, ownsSocket: true);
                    }
                    catch (Exception ex) { socket.Dispose(); last = ex; }
                }
                throw last ?? new SocketException((int)SocketError.HostUnreachable);
            },
            PooledConnectionLifetime = TimeSpan.FromMinutes(10),
            EnableMultipleHttp2Connections = true,
        };
        // Le certificat TLS de dns.adguard-dns.com est vérifié normalement.
        _http = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(8),
            DefaultRequestVersion = HttpVersion.Version20,
        };
    }

    public async Task<IPAddress[]> ResolveAsync(string host, CancellationToken ct = default)
    {
        host = host.Trim('[', ']').TrimEnd('.');
        if (IPAddress.TryParse(host, out var literal)) return new[] { literal };
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return new[] { IPAddress.Loopback };

        if (_cache.TryGetValue(host, out var cached) && cached.Expires > DateTime.UtcNow)
            return cached.Addresses;

        var v4 = QueryAsync(host, 1, ct);    // A
        var v6 = QueryAsync(host, 28, ct);   // AAAA
        (List<IPAddress> list, uint ttl) a = (new(), 300), aaaa = (new(), 300);
        Exception? error = null;
        try { a = await v4; } catch (Exception ex) when (!ct.IsCancellationRequested) { error = ex; }
        try { aaaa = await v6; } catch (Exception ex) when (!ct.IsCancellationRequested) { error ??= ex; }

        var all = a.list.Concat(aaaa.list).ToArray(); // IPv4 en premier : plus fiable sur la plupart des réseaux
        if (all.Length == 0)
        {
            if (error is not null) throw error; // serveur injoignable : pas de repli sur le DNS de la box
            throw new SocketException((int)SocketError.HostNotFound);
        }

        var ttl = Math.Clamp(Math.Min(a.list.Count > 0 ? a.ttl : uint.MaxValue, aaaa.list.Count > 0 ? aaaa.ttl : uint.MaxValue), 30u, 3600u);
        _cache[host] = (all, DateTime.UtcNow.AddSeconds(ttl));
        return all;
    }

    async Task<(List<IPAddress>, uint)> QueryAsync(string host, ushort type, CancellationToken ct)
    {
        var query = BuildQuery(host, type);
        var url = Endpoint + "?dns=" + Convert.ToBase64String(query).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        using var request = new HttpRequestMessage(HttpMethod.Get, url)
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionOrHigher,
        };
        request.Headers.Accept.ParseAdd("application/dns-message");
        using var response = await _http.SendAsync(request, ct);
        response.EnsureSuccessStatusCode();
        var data = await response.Content.ReadAsByteArrayAsync(ct);
        return ParseAnswers(data, type);
    }

    static byte[] BuildQuery(string host, ushort type)
    {
        var buf = new List<byte>(host.Length + 18)
        {
            0, 0,       // identifiant (0, recommandé par la RFC 8484)
            0x01, 0x00, // récursion demandée
            0, 1,       // 1 question
            0, 0, 0, 0, 0, 0,
        };
        foreach (var label in host.Split('.'))
        {
            var bytes = Encoding.ASCII.GetBytes(label);
            if (bytes.Length is 0 or > 63) throw new ArgumentException("Nom de domaine invalide", nameof(host));
            buf.Add((byte)bytes.Length);
            buf.AddRange(bytes);
        }
        buf.Add(0);
        buf.Add((byte)(type >> 8)); buf.Add((byte)type);
        buf.Add(0); buf.Add(1); // classe IN
        return buf.ToArray();
    }

    static (List<IPAddress>, uint) ParseAnswers(byte[] d, ushort wantedType)
    {
        var result = new List<IPAddress>();
        uint minTtl = 3600;
        if (d.Length < 12) return (result, minTtl);
        int rcode = d[3] & 0x0F;
        if (rcode is 2 or 5) throw new HttpRequestException($"Le serveur DNS a refusé la requête (code {rcode}).");
        if (rcode != 0) return (result, minTtl); // NXDOMAIN : domaine inexistant
        int qd = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(2 + 2));
        int an = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(6));
        int pos = 12;
        for (int i = 0; i < qd; i++) { SkipName(d, ref pos); pos += 4; }
        for (int i = 0; i < an && pos + 10 <= d.Length; i++)
        {
            SkipName(d, ref pos);
            ushort type = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos));
            uint ttl = BinaryPrimitives.ReadUInt32BigEndian(d.AsSpan(pos + 4));
            ushort len = BinaryPrimitives.ReadUInt16BigEndian(d.AsSpan(pos + 8));
            pos += 10;
            if (pos + len > d.Length) break;
            if (type == wantedType && (len == 4 || len == 16))
            {
                var ip = new IPAddress(d.AsSpan(pos, len));
                // AdGuard répond 0.0.0.0 / :: pour un domaine bloqué : on le traite comme inexistant.
                if (!ip.Equals(IPAddress.Any) && !ip.Equals(IPAddress.IPv6Any)) result.Add(ip);
                minTtl = Math.Min(minTtl, ttl);
            }
            pos += len;
        }
        return (result, minTtl);
    }

    static void SkipName(byte[] d, ref int pos)
    {
        while (pos < d.Length)
        {
            byte len = d[pos];
            if (len == 0) { pos++; return; }
            if ((len & 0xC0) == 0xC0) { pos += 2; return; } // pointeur de compression
            pos += len + 1;
        }
    }
}

/// <summary>
/// Relais local (127.0.0.1 uniquement) par lequel passe le moteur web : il résout les noms
/// via AdGuard DNS puis relaie les octets tels quels. Le HTTPS n'est jamais déchiffré.
/// </summary>
public sealed class SecureDnsProxy : IDisposable
{
    readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    readonly DohResolver _dns = new();
    public int Port { get; private set; }

    public void Start()
    {
        _listener.Start();
        Port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        _ = AcceptLoopAsync();
    }

    public Task<IPAddress[]> ResolveAsync(string host) => _dns.ResolveAsync(host);

    async Task AcceptLoopAsync()
    {
        while (true)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(); }
            catch { return; }
            _ = HandleAsync(client);
        }
    }

    async Task HandleAsync(TcpClient client)
    {
        using (client)
        {
            try
            {
                client.NoDelay = true;
                var cs = client.GetStream();
                var (head, extra) = await ReadHeadAsync(cs);
                if (head is null) return;

                var lines = head.Split("\r\n");
                var parts = lines[0].Split(' ');
                if (parts.Length < 3) return;
                string method = parts[0];
                string host; int port; Uri? httpUri = null;

                if (method == "CONNECT")
                {
                    if (!TrySplitHostPort(parts[1], out host, out port)) { await ReplyAsync(cs, "400 Bad Request"); return; }
                }
                else
                {
                    if (!Uri.TryCreate(parts[1], UriKind.Absolute, out httpUri) || httpUri.Scheme != "http")
                    { await ReplyAsync(cs, "400 Bad Request"); return; }
                    host = httpUri.Host; port = httpUri.Port;
                }

                using var server = await ConnectAsync(host, port);
                if (server is null) { await ReplyAsync(cs, "502 Bad Gateway"); return; }
                var ss = server.GetStream();

                if (method == "CONNECT")
                {
                    await cs.WriteAsync(Encoding.ASCII.GetBytes("HTTP/1.1 200 Connection Established\r\n\r\n"));
                }
                else
                {
                    // Requête HTTP en clair (rare : le mode HTTPS uniquement les évite) : une requête par connexion.
                    var sb = new StringBuilder($"{method} {httpUri!.PathAndQuery} {parts[2]}\r\n");
                    foreach (var line in lines.Skip(1))
                    {
                        if (line.Length == 0) continue;
                        var name = line.Split(':', 2)[0].Trim();
                        if (name.Equals("Proxy-Connection", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("Connection", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("Keep-Alive", StringComparison.OrdinalIgnoreCase)
                            || name.Equals("Proxy-Authorization", StringComparison.OrdinalIgnoreCase)) continue;
                        sb.Append(line).Append("\r\n");
                    }
                    sb.Append("Connection: close\r\n\r\n");
                    await ss.WriteAsync(Encoding.ASCII.GetBytes(sb.ToString()));
                }
                if (extra.Length > 0) await ss.WriteAsync(extra);

                await Task.WhenAll(
                    CopyAsync(cs, ss, server.Client),
                    CopyAsync(ss, cs, client.Client));
            }
            catch { /* connexion interrompue */ }
        }
    }

    async Task<TcpClient?> ConnectAsync(string host, int port)
    {
        IPAddress[] addresses;
        try { addresses = await _dns.ResolveAsync(host); }
        catch { return null; }
        foreach (var ip in addresses)
        {
            var tcp = new TcpClient(ip.AddressFamily) { NoDelay = true };
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
                await tcp.ConnectAsync(ip, port, cts.Token);
                return tcp;
            }
            catch { tcp.Dispose(); }
        }
        return null;
    }

    static async Task CopyAsync(Stream from, Stream to, Socket toSocket)
    {
        try { await from.CopyToAsync(to, 65536); } catch { }
        try { toSocket.Shutdown(SocketShutdown.Send); } catch { }
    }

    static async Task ReplyAsync(Stream s, string status) =>
        await s.WriteAsync(Encoding.ASCII.GetBytes($"HTTP/1.1 {status}\r\nContent-Length: 0\r\nConnection: close\r\n\r\n"));

    static async Task<(string?, byte[])> ReadHeadAsync(Stream s)
    {
        var buf = new byte[65536];
        int total = 0;
        while (total < buf.Length)
        {
            int n = await s.ReadAsync(buf.AsMemory(total));
            if (n == 0) return (null, Array.Empty<byte>());
            total += n;
            int end = buf.AsSpan(0, total).IndexOf("\r\n\r\n"u8);
            if (end >= 0)
                return (Encoding.ASCII.GetString(buf, 0, end), buf[(end + 4)..total]);
        }
        return (null, Array.Empty<byte>());
    }

    static bool TrySplitHostPort(string target, out string host, out int port)
    {
        host = ""; port = 0;
        int colon = target.LastIndexOf(':');
        if (colon <= 0 || !int.TryParse(target[(colon + 1)..], out port) || port is <= 0 or > 65535) return false;
        host = target[..colon].Trim('[', ']');
        return host.Length > 0;
    }

    public void Dispose()
    {
        try { _listener.Stop(); } catch { }
    }
}
