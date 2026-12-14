using System;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Enums;
using Screenbox.Core.Factories;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Messages;
using Screenbox.Core.Models;
using Screenbox.Core.Services;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;
using Windows.Storage.Pickers;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class PlaylistsPageViewModelTests
{
    private static MediaViewModel CreateDummyMedia(string name = "Track 1") =>
        new(new UriMediaSource(new Uri($"https://example.com/{Uri.EscapeDataString(name)}.mp3"))) { Name = name };

    private static (PlaylistsPageViewModel ViewModel, RecordingFilesService FilesService, StubPlaylistService PlaylistService, PlaylistsContext Context) CreateViewModel(bool isXbox = false)
    {
        var filesService = new RecordingFilesService();
        var platformInfo = new StubPlatformInfoService(isXbox);
        var generalSettings = new GeneralSettingsContext(new MemorySettingsStorage(), platformInfo);
        var pickerService = new InAppPickerService(filesService, platformInfo, generalSettings);
        var playlistService = new StubPlaylistService();
        var context = new PlaylistsContext();
        var selection = new SelectionViewModel();
        var vm = new PlaylistsPageViewModel(pickerService, playlistService, context, selection);
        return (vm, filesService, playlistService, context);
    }

    [Test]
    public async Task ImportPlaylistCommand_WhenCancelled_DoesNotCallPlaylistService()
    {
        (PlaylistsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, PlaylistsContext context) = CreateViewModel();
        filesService.PickFileResult = null;

        try
        {
            await vm.ImportPlaylistCommand.ExecuteAsync(null);

            await Assert.That(filesService.PickFileCalls).HasSingleItem();
            await Assert.That(filesService.PickFileCalls[0]).Contains(".m3u8");
            await Assert.That(filesService.PickFileCalls[0]).Contains(".m3u");
            await Assert.That(playlistService.ImportCalls).IsEmpty();
            await Assert.That(context.Playlists).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ImportPlaylistCommand_WhenPlaylistFileHasZeroItems_SkipsInsertion()
    {
        using var fixture = new TestDirectoryFixture();
        string filePath = Path.Combine(fixture.DirectoryPath, "empty.m3u8");
        await File.WriteAllTextAsync(filePath, "#EXTM3U");
        StorageFile file = await StorageFile.GetFileFromPathAsync(filePath);

        (PlaylistsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, PlaylistsContext context) = CreateViewModel();
        filesService.PickFileResult = file;
        playlistService.ImportResult = Array.Empty<MediaViewModel>();

        try
        {
            await vm.ImportPlaylistCommand.ExecuteAsync(null);

            await Assert.That(playlistService.ImportCalls).HasSingleItem();
            await Assert.That(playlistService.ImportCalls[0]).IsSameReferenceAs(file);
            await Assert.That(context.Playlists).IsEmpty();
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ExportPlaylistAsync_WhenCancelledOrConfirmed_DelegatesCorrectly()
    {
        (PlaylistsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, _) = CreateViewModel();
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var playlist = new PlaylistViewModel(
            playlistService,
            null!,
            mediaFactory,
            NullLogger<PlaylistViewModel>.Instance,
            new StrongReferenceMessenger())
        {
            Name = "Road Trip"
        };

        using var fixture = new TestDirectoryFixture();
        string exportPath = Path.Combine(fixture.DirectoryPath, "exported.m3u8");
        await File.WriteAllTextAsync(exportPath, string.Empty);
        StorageFile exportFile = await StorageFile.GetFileFromPathAsync(exportPath);

        var track = CreateDummyMedia("Song A");
        await playlist.AddItemsAsync((MediaViewModel[])[track]);

        try
        {
            filesService.PickSaveFileResult = null;
            await vm.ExportPlaylistAsync(playlist);
            await Assert.That(playlistService.ExportCalls).IsEmpty();

            filesService.PickSaveFileResult = exportFile;
            await vm.ExportPlaylistAsync(playlist);

            await Assert.That(filesService.PickSaveFileCalls.Count).IsEqualTo(2);
            await Assert.That(filesService.PickSaveFileCalls[1].SuggestedFileName).IsEqualTo("Road Trip");
            await Assert.That(filesService.PickSaveFileCalls[1].StartLocation).IsEqualTo(PickerLocationId.MusicLibrary);
            await Assert.That(playlistService.ExportCalls).HasSingleItem();
            await Assert.That(playlistService.ExportCalls[0].Items).HasSingleItem();
            await Assert.That(playlistService.ExportCalls[0].Items[0]).IsSameReferenceAs(track);
            await Assert.That(playlistService.ExportCalls[0].File).IsSameReferenceAs(exportFile);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task ImportAndExportPlaylist_OnXbox_UseInAppPickersWithZeroSystemPickers()
    {
        (PlaylistsPageViewModel vm, RecordingFilesService filesService, StubPlaylistService playlistService, _) = CreateViewModel(isXbox: true);
        var mediaFactory = new MediaViewModelFactory(new MediaSourceFactory(filesService), new LibraryContext());
        var playlist = new PlaylistViewModel(
            playlistService,
            null!,
            mediaFactory,
            NullLogger<PlaylistViewModel>.Instance,
            new StrongReferenceMessenger())
        {
            Name = "Console Favorites"
        };
        await playlist.AddItemsAsync((MediaViewModel[])[CreateDummyMedia("Song Z")]);

        using var fixture = new TestDirectoryFixture();
        string importPath = Path.Combine(fixture.DirectoryPath, "import.m3u8");
        await File.WriteAllTextAsync(importPath, "#EXTM3U");
        StorageFile importFile = await StorageFile.GetFileFromPathAsync(importPath);
        StorageFolder exportFolder = await StorageFolder.GetFolderFromPathAsync(fixture.DirectoryPath);

        playlistService.ImportResult = Array.Empty<MediaViewModel>();

        object recipient = new();
        WeakReferenceMessenger.Default.Register<InAppPickerRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromFiles((StorageFile[])[importFile])));
        WeakReferenceMessenger.Default.Register<InAppSavePlaylistRequestMessage>(
            recipient,
            (_, msg) => msg.Reply(InAppPickerResult.FromExportTarget(exportFolder, "console_fav.m3u8")));

        try
        {
            await vm.ImportPlaylistCommand.ExecuteAsync(null);
            await vm.ExportPlaylistAsync(playlist);

            await Assert.That(filesService.PickFileCalls).IsEmpty();
            await Assert.That(filesService.PickSaveFileCalls).IsEmpty();
            await Assert.That(playlistService.ImportCalls).HasSingleItem();
            await Assert.That(playlistService.ExportCalls).HasSingleItem();
            await Assert.That(playlistService.ExportCalls[0].File.Name).IsEqualTo("console_fav.m3u8");
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
            WeakReferenceMessenger.Default.UnregisterAll(recipient);
        }
    }
}
