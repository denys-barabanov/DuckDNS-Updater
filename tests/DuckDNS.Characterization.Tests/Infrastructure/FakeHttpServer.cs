using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;

namespace DuckDNS.Characterization.Tests.Infrastructure;

/// <summary>
/// A minimal HTTP/1.1 server on 127.0.0.1 that stands in for Duck DNS and for IP web services.
/// It records every request and answers with the response configured for its path (a body,
/// another status or a redirect), or with 404 when nothing is configured. Each connection carries one request.
/// </summary>
/// <remarks>
/// A raw socket server is used instead of HttpListener: HttpListener without administrator
/// rights accepts only the host name "localhost", which resolves to ::1 first. A request bound to
/// an IPv4 address (DDnsDomain.BindIP) to such a host never completed in the tests (D-9),
/// most likely because the original code keeps offering the IPv4 address for the IPv6 endpoint.
/// </remarks>
internal sealed class FakeHttpServer : IDisposable
{
    #region Fields

    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly ConcurrentDictionary<string, CannedResponse> _responses = new(StringComparer.Ordinal);
    private readonly ConcurrentQueue<RecordedRequest> _requests = new();

    #endregion Fields

    #region Constructors

    public FakeHttpServer()
    {
        _listener.Start();
        int port = ((IPEndPoint)_listener.LocalEndpoint).Port;
        BaseUrl = "http://127.0.0.1:" + port + "/";
        Task.Run(AcceptAsync);
    }

    #endregion Constructors

    #region Properties

    /// <summary>
    /// The server root, ending with a slash.
    /// </summary>
    public string BaseUrl { get; }

    /// <summary>
    /// The Duck DNS URL template pointed at this server, in the format of DDns.ServiceURL.
    /// </summary>
    public string UpdateUrlTemplate => BaseUrl + "update?domains=<DOM>&token=<TKN>&ip=<IP4>&ipv6=<IP6>";

    public IReadOnlyList<RecordedRequest> Requests => [.. _requests];

    #endregion Properties

    #region Methods

    public void Respond(string path, string body)
    {
        _responses[path] = new CannedResponse("200 OK", body, null);
    }

    /// <summary>
    /// Answers the path with the given status line, for example "500 Internal Server Error", and body.
    /// </summary>
    public void RespondWithStatus(string path, string status, string body)
    {
        _responses[path] = new CannedResponse(status, body, null);
    }

    /// <summary>
    /// Answers the path with "302 Found" and a Location header pointing at the given path of this server.
    /// </summary>
    public void Redirect(string path, string targetPath)
    {
        string location = BaseUrl + targetPath.TrimStart('/');
        _responses[path] = new CannedResponse("302 Found", string.Empty, location);
    }

    public void Dispose()
    {
        _listener.Stop();
    }

    /// <summary>
    /// A port on 127.0.0.1 that nothing listens on right now.
    /// </summary>
    public static int GetFreePort()
    {
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        int port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        return port;
    }

    private async Task AcceptAsync()
    {
        while (true)
        {
            TcpClient client;
            try
            {
                client = await _listener.AcceptTcpClientAsync().ConfigureAwait(false);
            }
            catch (Exception e) when (e is ObjectDisposedException or SocketException)
            {
                return;
            }
            _ = Task.Run(() => Serve(client));
        }
    }

    private void Serve(TcpClient client)
    {
        using (client)
        using (NetworkStream stream = client.GetStream())
        {
            var reader = new StreamReader(stream, Encoding.ASCII);
            string requestLine = reader.ReadLine();
            if (requestLine == null)
                return;
            while (!string.IsNullOrEmpty(reader.ReadLine()))
            {
                // Skip the headers.
            }

            // "GET /path?query HTTP/1.1"
            string rawUrl = requestLine.Split(' ')[1];
            var remote = (IPEndPoint)client.Client.RemoteEndPoint;
            _requests.Enqueue(new RecordedRequest(rawUrl, remote.Address));

            int queryStart = rawUrl.IndexOf('?');
            string path = queryStart < 0 ? rawUrl : rawUrl.Substring(0, queryStart);
            if (!_responses.TryGetValue(path, out CannedResponse response))
                response = new CannedResponse("404 Not Found", string.Empty, null);
            byte[] body = Encoding.ASCII.GetBytes(response.Body);
            string location = response.Location != null ? "Location: " + response.Location + "\r\n" : string.Empty;
            string head =
                "HTTP/1.1 " + response.Status + "\r\n" +
                location +
                "Content-Type: text/plain\r\n" +
                "Content-Length: " + body.Length + "\r\n" +
                "Connection: close\r\n\r\n";
            byte[] headBytes = Encoding.ASCII.GetBytes(head);
            stream.Write(headBytes, 0, headBytes.Length);
            stream.Write(body, 0, body.Length);
        }
    }

    #endregion Methods
}