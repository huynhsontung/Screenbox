using System;
using System.Collections.Generic;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Models;
using Screenbox.Core.Services;

namespace Screenbox.Core.Tests.Services;

public sealed class VlcNetworkBrowserBackendTests
{
    private static async Task RunLoopbackServerAsync(
        Func<string, string, (int StatusCode, string StatusText, string ContentType, string Body)> responder,
        int expectedRequests,
        Func<Uri, Task> clientAction)
    {
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        int port = ((IPEndPoint)listener.LocalEndpoint).Port;
        var baseUri = new Uri($"http://127.0.0.1:{port}/dav/");

        using var serverCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        Task serverTask = Task.Run(async () =>
        {
            for (int i = 0; i < expectedRequests; i++)
            {
                using TcpClient client = await listener.AcceptTcpClientAsync(serverCts.Token);
                using NetworkStream stream = client.GetStream();
                using var reader = new StreamReader(stream, Encoding.ASCII, leaveOpen: true);

                string? requestLine = await reader.ReadLineAsync(serverCts.Token);
                if (string.IsNullOrEmpty(requestLine))
                {
                    break;
                }

                string[] parts = requestLine.Split(' ');
                string method = parts.Length > 0 ? parts[0] : string.Empty;
                string path = parts.Length > 1 ? parts[1] : "/";

                int contentLength = 0;
                while (true)
                {
                    string? header = await reader.ReadLineAsync(serverCts.Token);
                    if (string.IsNullOrEmpty(header))
                    {
                        break;
                    }

                    if (header.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase) &&
                        int.TryParse(header["Content-Length:".Length..].Trim(), out int len))
                    {
                        contentLength = len;
                    }
                }

                if (contentLength > 0)
                {
                    char[] discard = new char[contentLength];
                    int read = 0;
                    while (read < contentLength)
                    {
                        int n = await reader.ReadAsync(discard.AsMemory(read, contentLength - read), serverCts.Token);
                        if (n == 0)
                        {
                            break;
                        }

                        read += n;
                    }
                }

                (int statusCode, string statusText, string contentType, string body) = responder(method, path);
                byte[] bodyBytes = Encoding.UTF8.GetBytes(body);
                string responseHeader =
                    $"HTTP/1.1 {statusCode} {statusText}\r\n" +
                    $"Content-Type: {contentType}\r\n" +
                    $"Content-Length: {bodyBytes.Length}\r\n" +
                    "Connection: close\r\n\r\n";
                byte[] headerBytes = Encoding.ASCII.GetBytes(responseHeader);
                await stream.WriteAsync(headerBytes, serverCts.Token);
                await stream.WriteAsync(bodyBytes, serverCts.Token);
                await stream.FlushAsync(serverCts.Token);
            }
        }, serverCts.Token);

        try
        {
            await clientAction(baseUri);
            await serverTask;
        }
        finally
        {
            listener.Stop();
        }
    }

    [Test]
    public async Task BrowseUriAsync_HttpPropfind200OkXhtml_FallsBackToHtmlDirectoryAndReturnsEntries()
    {
        var methods = new List<string>();
        const string xhtmlBody = """
            <?xml version="1.0" encoding="utf-8"?>
            <html xmlns="http://www.w3.org/1999/xhtml">
              <body>
                <a href="Movies/">Movies/</a>
                <a href="trailer.mp4">trailer.mp4</a>
              </body>
            </html>
            """;

        await RunLoopbackServerAsync(
            (method, _) =>
            {
                methods.Add(method);
                return (200, "OK", "text/html; charset=utf-8", xhtmlBody);
            },
            expectedRequests: 2,
            async baseUri =>
            {
                var backend = new VlcNetworkBrowserBackend(NullLogger<VlcNetworkBrowserBackend>.Instance);
                NetworkBrowseResult result = await backend.BrowseUriAsync(
                    baseUri,
                    NetworkProtocol.Http,
                    null,
                    null,
                    "src-http",
                    null,
                    TimeSpan.FromSeconds(5));

                await Assert.That(result.IsSuccess).IsTrue();
                await Assert.That(methods.Count).IsEqualTo(2);
                await Assert.That(methods[0]).IsEqualTo("PROPFIND");
                await Assert.That(methods[1]).IsEqualTo("GET");
                await Assert.That(result.Entries.Count).IsEqualTo(2);
                await Assert.That(result.Entries[0].Kind).IsEqualTo(BrowseEntryKind.Folder);
                await Assert.That(result.Entries[1].Kind).IsEqualTo(BrowseEntryKind.MediaFile);
                await Assert.That(result.Entries[1].Name).IsEqualTo("trailer.mp4");
            });
    }

    [Test]
    public async Task BrowseUriAsync_WebDavEmpty207MultiStatus_ReturnsEmptySuccessWithoutHtmlFallback()
    {
        var methods = new List<string>();
        const string emptyMultiStatus = """
            <?xml version="1.0" encoding="utf-8"?>
            <D:multistatus xmlns:D="DAV:" />
            """;

        await RunLoopbackServerAsync(
            (method, _) =>
            {
                methods.Add(method);
                return (207, "Multi-Status", "application/xml; charset=utf-8", emptyMultiStatus);
            },
            expectedRequests: 1,
            async baseUri =>
            {
                var backend = new VlcNetworkBrowserBackend(NullLogger<VlcNetworkBrowserBackend>.Instance);
                NetworkBrowseResult result = await backend.BrowseUriAsync(
                    baseUri,
                    NetworkProtocol.Http,
                    null,
                    null,
                    "src-dav",
                    null,
                    TimeSpan.FromSeconds(5));

                await Assert.That(result.IsSuccess).IsTrue();
                await Assert.That(result.Entries).IsEmpty();
                await Assert.That(methods).HasSingleItem();
                await Assert.That(methods[0]).IsEqualTo("PROPFIND");
            });
    }

    [Test]
    public async Task BrowseUriAsync_WebDav207MultiStatus_RejectsCrossSchemeAndCrossHostHrefs()
    {
        const string multiStatusWithInjections = """
            <?xml version="1.0" encoding="utf-8"?>
            <d:multistatus xmlns:d="DAV:">
              <d:response>
                <d:href>/dav/</d:href>
                <d:propstat><d:prop><d:resourcetype><d:collection/></d:resourcetype></d:prop></d:propstat>
              </d:response>
              <d:response>
                <d:href>file:///C:/Windows/System32/test.mp4</d:href>
                <d:propstat><d:prop><d:displayname>Local File</d:displayname></d:prop></d:propstat>
              </d:response>
              <d:response>
                <d:href>https://evil.example/evil.mp4</d:href>
                <d:propstat><d:prop><d:displayname>Cross Scheme</d:displayname></d:prop></d:propstat>
              </d:response>
              <d:response>
                <d:href>http://other.local/other.mp4</d:href>
                <d:propstat><d:prop><d:displayname>Cross Host</d:displayname></d:prop></d:propstat>
              </d:response>
              <d:response>
                <d:href>/dav/valid.mkv</d:href>
                <d:propstat><d:prop><d:displayname>Valid Movie</d:displayname></d:prop></d:propstat>
              </d:response>
            </d:multistatus>
            """;

        await RunLoopbackServerAsync(
            (_, _) => (207, "Multi-Status", "application/xml; charset=utf-8", multiStatusWithInjections),
            expectedRequests: 1,
            async baseUri =>
            {
                var backend = new VlcNetworkBrowserBackend(NullLogger<VlcNetworkBrowserBackend>.Instance);
                NetworkBrowseResult result = await backend.BrowseUriAsync(
                    baseUri,
                    NetworkProtocol.WebDav,
                    null,
                    null,
                    "src-dav",
                    null,
                    TimeSpan.FromSeconds(5));

                await Assert.That(result.IsSuccess).IsTrue();
                await Assert.That(result.Entries).HasSingleItem();
                await Assert.That(result.Entries[0].Name).IsEqualTo("Valid Movie");
                await Assert.That(result.Entries[0].Uri!.AbsolutePath).IsEqualTo("/dav/valid.mkv");
            });
    }

    [Test]
    public async Task BrowseUriAsync_HtmlDirectory_ExcludesDataHrefLinkTagCrossPortAndSiblingPaths()
    {
        await RunLoopbackServerAsync(
            (method, _) =>
            {
                if (string.Equals(method, "PROPFIND", StringComparison.OrdinalIgnoreCase))
                {
                    return (405, "Method Not Allowed", "text/plain", string.Empty);
                }

                const string html = """
                    <html>
                      <head>
                        <link rel="stylesheet" href="/dav/style.srt" />
                      </head>
                      <body>
                        <a data-href="injected.srt">Injected data-href</a>
                        <a href="http://127.0.0.1:65432/dav/cross_port.srt">Cross port</a>
                        <a href="/other_dir/outside.srt">Outside dir</a>
                        <a href="/dav_sibling/sibling.srt">Sibling prefix</a>
                        <a title="x href='fake.srt'" data-href="ignored.srt" href="valid.srt">Valid subtitle</a>
                      </body>
                    </html>
                    """;
                return (200, "OK", "text/html; charset=utf-8", html);
            },
            expectedRequests: 2,
            async baseUri =>
            {
                var backend = new VlcNetworkBrowserBackend(NullLogger<VlcNetworkBrowserBackend>.Instance);
                NetworkBrowseResult result = await backend.BrowseUriAsync(
                    baseUri,
                    NetworkProtocol.Http,
                    null,
                    null,
                    "src-html",
                    mediaPlayer: null,
                    TimeSpan.FromSeconds(5),
                    (string[])[".srt"]);

                await Assert.That(result.IsSuccess).IsTrue();
                await Assert.That(result.Entries).HasSingleItem();
                await Assert.That(result.Entries[0].Name).IsEqualTo("valid.srt");
                await Assert.That(result.Entries[0].Uri).IsEqualTo(new Uri(baseUri, "valid.srt"));
            });
    }

    [Test]
    public async Task BrowseUriAsync_HtmlDirectory_ExcludesUnderscoreAndDotPrefixedHrefAttributes()
    {
        await RunLoopbackServerAsync(
            (method, _) =>
            {
                if (string.Equals(method, "PROPFIND", StringComparison.OrdinalIgnoreCase))
                {
                    return (405, "Method Not Allowed", "text/plain", string.Empty);
                }

                const string html = """
                    <html>
                      <body>
                        <a data_href="https://other.test/bad.mkv" href="good.mkv">Good Movie</a>
                        <a x.href="https://other.test/bad2.mkv" href="good2.mkv">Good Movie 2</a>
                        <a data_href="only_bad.mkv">Bad Only</a>
                      </body>
                    </html>
                    """;
                return (200, "OK", "text/html; charset=utf-8", html);
            },
            expectedRequests: 2,
            async baseUri =>
            {
                var backend = new VlcNetworkBrowserBackend(NullLogger<VlcNetworkBrowserBackend>.Instance);
                NetworkBrowseResult result = await backend.BrowseUriAsync(
                    baseUri,
                    NetworkProtocol.Http,
                    null,
                    null,
                    "src-html",
                    mediaPlayer: null,
                    TimeSpan.FromSeconds(5),
                    (string[])[".mkv"]);

                await Assert.That(result.IsSuccess).IsTrue();
                await Assert.That(result.Entries.Count).IsEqualTo(2);
                await Assert.That(result.Entries[0].Name).IsEqualTo("good.mkv");
                await Assert.That(result.Entries[0].Uri).IsEqualTo(new Uri(baseUri, "good.mkv"));
                await Assert.That(result.Entries[1].Name).IsEqualTo("good2.mkv");
                await Assert.That(result.Entries[1].Uri).IsEqualTo(new Uri(baseUri, "good2.mkv"));
            });
    }
}
