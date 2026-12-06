using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;

namespace Screenbox.Core.Tests.Services;

public sealed class NetworkSourceServiceTests
{
    private static async Task<(
        NetworkSourceService Service,
        DatabaseService Database,
        MemoryCredentialVaultService Vault,
        StubNetworkBrowserBackend Backend,
        RecordingLogger<NetworkSourceService> Logger,
        StrongReferenceMessenger Messenger)> CreateServiceAsync(string dbFolderPath)
    {
        var database = new DatabaseService(NullLogger<DatabaseService>.Instance)
        {
            DbFolderPath = dbFolderPath
        };
        await database.InitializeAsync();
        var vault = new MemoryCredentialVaultService();
        var backend = new StubNetworkBrowserBackend();
        var logger = new RecordingLogger<NetworkSourceService>();
        var messenger = new StrongReferenceMessenger();
        var service = new NetworkSourceService(database, vault, backend, logger, messenger);
        return (service, database, vault, backend, logger, messenger);
    }

    [Test]
    public async Task AddPinListAndRemove_AllProtocols_PersistsInSqliteAndBroadcastsMessages()
    {
        using var fixture = new TestDirectoryFixture();
        (NetworkSourceService service, _, MemoryCredentialVaultService vault, _, _, StrongReferenceMessenger messenger) =
            await CreateServiceAsync(fixture.DirectoryPath);

        int changedMessages = 0;
        messenger.Register<NetworkSourcesChangedMessage>(this, (_, _) => changedMessages++);

        NetworkProtocol[] protocols =
        [
            NetworkProtocol.Smb,
            NetworkProtocol.Http,
            NetworkProtocol.Https,
            NetworkProtocol.Ftp,
            NetworkProtocol.WebDav,
            NetworkProtocol.Upnp
        ];

        var savedIds = new List<string>();
        for (int i = 0; i < protocols.Length; i++)
        {
            NetworkProtocol protocol = protocols[i];
            NetworkSource saved = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
                null,
                $"Source {protocol}",
                protocol,
                $"192.168.1.{10 + i}",
                "media",
                null,
                "alice",
                "s3cr3t!",
                IsPinned: i % 2 == 0));
            savedIds.Add(saved.Id);
        }

        await Assert.That(changedMessages).IsEqualTo(protocols.Length);

        IReadOnlyList<NetworkSource> all = await service.ListSourcesAsync();
        await Assert.That(all.Count).IsEqualTo(protocols.Length);

        IReadOnlyList<NetworkSource> pinned = await service.GetPinnedSourcesAsync();
        await Assert.That(pinned.Count).IsEqualTo(3);

        await service.SetPinnedAsync(savedIds[1], true);
        pinned = await service.GetPinnedSourcesAsync();
        await Assert.That(pinned.Count).IsEqualTo(4);

        await service.RemoveSourceAsync(savedIds[0]);
        all = await service.ListSourcesAsync();
        await Assert.That(all.Count).IsEqualTo(protocols.Length - 1);
        await Assert.That(vault.TryGetSecret(savedIds[0], "alice")).IsNull();
        await Assert.That(vault.TryGetSecret(savedIds[1], "alice")).IsEqualTo("s3cr3t!");
    }

    [Test]
    public async Task AddOrUpdateSourceAsync_RejectsInvalidAndDuplicateInputs_AndNeverLogsOrPersistsSecrets()
    {
        using var fixture = new TestDirectoryFixture();
        (NetworkSourceService service, _, MemoryCredentialVaultService vault, StubNetworkBrowserBackend backend, RecordingLogger<NetworkSourceService> logger, _) =
            await CreateServiceAsync(fixture.DirectoryPath);

        const string secret = "s3cr3t!";

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "", NetworkProtocol.Smb, "nas.local", "movies", null, null, secret, true)))
            .Throws<ArgumentException>();

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "NAS", NetworkProtocol.Smb, "", "movies", null, null, secret, true)))
            .Throws<ArgumentException>();

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "NAS", (NetworkProtocol)999, "nas.local", "movies", null, null, secret, true)))
            .Throws<ArgumentException>();

        foreach (int invalidPort in new[] { 0, -1, 65536 })
        {
            await Assert.That(async () => await service.AddOrUpdateSourceAsync(
                new NetworkSourceInput(null, "NAS", NetworkProtocol.Smb, "nas.local", "movies", invalidPort, null, secret, true)))
                .Throws<ArgumentOutOfRangeException>();
        }

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "NAS", NetworkProtocol.Smb, "user:pass@nas.local", "movies", null, null, secret, true)))
            .Throws<ArgumentException>();

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "NAS", NetworkProtocol.Http, "file://nas.local", "movies", null, null, secret, true)))
            .Throws<ArgumentException>();

        NetworkSource valid = await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "Living Room NAS", NetworkProtocol.Smb, "nas.local", "/movies/", null, "mediauser", secret, true));

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(
            new NetworkSourceInput(null, "Duplicate NAS", NetworkProtocol.Smb, "NAS.LOCAL", "movies", 445, "other", secret, false)))
            .Throws<InvalidOperationException>();

        await Assert.That(valid.ToSanitizedUri()!.OriginalString).IsEqualTo("smb://nas.local/movies");
        await Assert.That(valid.ToSanitizedUri()!.UserInfo).IsEqualTo(string.Empty);
        await Assert.That(vault.TryGetSecret(valid.Id, "mediauser")).IsEqualTo(secret);

        foreach ((_, string message, Exception? ex) in logger.Entries)
        {
            await Assert.That(message.Contains(secret, StringComparison.Ordinal)).IsFalse();
            if (ex is not null)
            {
                await Assert.That(ex.Message.Contains(secret, StringComparison.Ordinal)).IsFalse();
            }
        }

        backend.BrowseHandler = (_, _, username, password, _) =>
        {
            return username == "mediauser" && password == secret
                ? NetworkBrowseResult.Success(Array.Empty<BrowseEntry>())
                : NetworkBrowseResult.Failure(NetworkBrowseErrorKind.AuthenticationFailed);
        };

        NetworkBrowseResult browseResult = await service.BrowseAsync(BrowseTarget.FromNetworkSource(valid), null);
        await Assert.That(browseResult.IsSuccess).IsTrue();
        await Assert.That(backend.BrowseCalls).HasSingleItem();
        await Assert.That(backend.BrowseCalls[0].Uri.UserInfo).IsEqualTo(string.Empty);
        await Assert.That(backend.BrowseCalls[0].Password).IsEqualTo(secret);
    }

    [Test]
    public async Task BrowseAsync_TimeoutOrUnreachable_PreservesSavedSourceUntilRemoved()
    {
        using var fixture = new TestDirectoryFixture();
        (NetworkSourceService service, _, _, StubNetworkBrowserBackend backend, _, _) =
            await CreateServiceAsync(fixture.DirectoryPath);

        NetworkSource source = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            null,
            "Offline NAS",
            NetworkProtocol.Smb,
            "192.168.1.99",
            "videos",
            null,
            null,
            null,
            IsPinned: true));

        backend.BrowseHandler = (_, _, _, _, _) =>
            NetworkBrowseResult.Failure(NetworkBrowseErrorKind.Timeout, "Timed out");

        NetworkBrowseResult timeoutResult = await service.BrowseAsync(BrowseTarget.FromNetworkSource(source), null);
        await Assert.That(timeoutResult.IsSuccess).IsFalse();
        await Assert.That(timeoutResult.ErrorKind).IsEqualTo(NetworkBrowseErrorKind.Timeout);

        IReadOnlyList<NetworkSource> stillSaved = await service.ListSourcesAsync();
        await Assert.That(stillSaved).HasSingleItem();
        await Assert.That(stillSaved[0].Id).IsEqualTo(source.Id);

        await service.RemoveSourceAsync(source.Id);
        IReadOnlyList<NetworkSource> afterRemove = await service.ListSourcesAsync();
        await Assert.That(afterRemove).IsEmpty();
    }

    [Test]
    public async Task AddOrUpdateSourceAsync_NormalizesIpv6AndRejectsBracketedVsUnbracketedDuplicates()
    {
        using var fixture = new TestDirectoryFixture();
        (NetworkSourceService service, _, _, _, _, _) = await CreateServiceAsync(fixture.DirectoryPath);

        NetworkSource saved = await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            null,
            "IPv6 NAS",
            NetworkProtocol.Smb,
            "[::1]",
            "media",
            null,
            null,
            null,
            IsPinned: true));

        await Assert.That(saved.Host).IsEqualTo("::1");
        await Assert.That(saved.ToSanitizedUri()!.OriginalString).IsEqualTo("smb://[::1]/media");

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            null,
            "IPv6 Unbracketed Dup",
            NetworkProtocol.Smb,
            "::1",
            "media",
            null,
            null,
            null,
            IsPinned: false)))
            .Throws<InvalidOperationException>();

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            null,
            "IPv6 Expanded Dup",
            NetworkProtocol.Smb,
            "[0:0:0:0:0:0:0:1]",
            "media",
            445,
            null,
            null,
            IsPinned: false)))
            .Throws<InvalidOperationException>();

        await Assert.That(async () => await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            null,
            "Bracketed IPv4",
            NetworkProtocol.Smb,
            "[127.0.0.1]",
            "media",
            null,
            null,
            null,
            IsPinned: false)))
            .Throws<ArgumentException>();
    }

    [Test]
    public async Task AddOrUpdateSourceAsync_UpdateWithEmptyPasswordOrChangedUsername_ClearsStaleVaultSecret()
    {
        using var fixture = new TestDirectoryFixture();
        (NetworkSourceService service, _, MemoryCredentialVaultService vault, _, _, _) =
            await CreateServiceAsync(fixture.DirectoryPath);

        await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "s1",
            "Auth NAS",
            NetworkProtocol.Smb,
            "nas.local",
            "movies",
            null,
            "alice",
            "AliceSecret!1",
            IsPinned: false));
        await Assert.That(vault.TryGetSecret("s1", "alice")).IsEqualTo("AliceSecret!1");

        await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "s1",
            "Auth NAS",
            NetworkProtocol.Smb,
            "nas.local",
            "movies",
            null,
            "bob",
            string.Empty,
            IsPinned: false));
        await Assert.That(vault.TryGetSecret("s1", "alice")).IsNull();
        await Assert.That(vault.TryGetSecret("s1", "bob")).IsNull();

        await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "s1",
            "Auth NAS",
            NetworkProtocol.Smb,
            "nas.local",
            "movies",
            null,
            "bob",
            "BobSecret!2",
            IsPinned: false));
        await Assert.That(vault.TryGetSecret("s1", "bob")).IsEqualTo("BobSecret!2");

        await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "s1",
            "Auth NAS",
            NetworkProtocol.Smb,
            "nas.local",
            "movies",
            null,
            "carol",
            "CarolSecret!3",
            IsPinned: false));
        await Assert.That(vault.TryGetSecret("s1", "bob")).IsNull();
        await Assert.That(vault.TryGetSecret("s1", "carol")).IsEqualTo("CarolSecret!3");

        await service.AddOrUpdateSourceAsync(new NetworkSourceInput(
            "s1",
            "Auth NAS",
            NetworkProtocol.Smb,
            "nas.local",
            "movies",
            null,
            "carol",
            null,
            IsPinned: false));
        await Assert.That(vault.TryGetSecret("s1", "carol")).IsNull();
    }
}
