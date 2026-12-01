using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;
using Windows.Storage;

namespace Screenbox.Core.Tests.ViewModels;

[NotInParallel("DefaultMessenger")]
public sealed class NetworkPageViewModelTests
{
    [Test]
    public async Task OnNavigatedTo_NullPreservesAndEmptyFolderListClearsBreadcrumbsSafely()
    {
        var vm = new NetworkPageViewModel();

        try
        {
            vm.Breadcrumbs.Add("Stale");
            vm.TitleText = "Stale";
            vm.OnNavigatedTo(null);
            await Assert.That(vm.Breadcrumbs).HasSingleItem();
            await Assert.That(vm.TitleText).IsEqualTo("Stale");

            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), null));
            await Assert.That(vm.Breadcrumbs).HasSingleItem();
            await Assert.That(vm.TitleText).IsEqualTo("Stale");

            vm.OnNavigatedTo(Array.Empty<StorageFolder>());
            await Assert.That(vm.Breadcrumbs).IsEmpty();
            await Assert.That(vm.TitleText).IsEqualTo(string.Empty);

            vm.Breadcrumbs.Add("StaleAgain");
            vm.TitleText = "StaleAgain";
            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), Array.Empty<StorageFolder>()));
            await Assert.That(vm.Breadcrumbs).IsEmpty();
            await Assert.That(vm.TitleText).IsEqualTo(string.Empty);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task OnNavigatedTo_FolderList_UpdatesBreadcrumbsAndTitleText()
    {
        using var fixture = new TestDirectoryFixture();
        string rootPath = Path.Combine(fixture.DirectoryPath, "NAS");
        string subPath = Path.Combine(rootPath, "Movies");
        Directory.CreateDirectory(subPath);

        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(rootPath);
        StorageFolder subFolder = await StorageFolder.GetFolderFromPathAsync(subPath);

        var vm = new NetworkPageViewModel();

        try
        {
            vm.OnNavigatedTo((StorageFolder[])[rootFolder, subFolder]);

            await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
            await Assert.That(vm.Breadcrumbs[0]).IsEqualTo(rootFolder.DisplayName);
            await Assert.That(vm.Breadcrumbs[1]).IsEqualTo(subFolder.DisplayName);
            await Assert.That(vm.TitleText).IsEqualTo(subFolder.DisplayName);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }

    [Test]
    public async Task OnNavigatedTo_NavigationMetadataWithFolderList_UpdatesBreadcrumbsAndTitleText()
    {
        using var fixture = new TestDirectoryFixture();
        string rootPath = Path.Combine(fixture.DirectoryPath, "MediaServer");
        string subPath = Path.Combine(rootPath, "4K");
        Directory.CreateDirectory(subPath);

        StorageFolder rootFolder = await StorageFolder.GetFolderFromPathAsync(rootPath);
        StorageFolder subFolder = await StorageFolder.GetFolderFromPathAsync(subPath);

        var vm = new NetworkPageViewModel();

        try
        {
            IReadOnlyList<StorageFolder> folders = (StorageFolder[])[rootFolder, subFolder];
            vm.OnNavigatedTo(new NavigationMetadata(typeof(NetworkPageViewModel), folders));

            await Assert.That(vm.Breadcrumbs.Count).IsEqualTo(2);
            await Assert.That(vm.Breadcrumbs[0]).IsEqualTo(rootFolder.DisplayName);
            await Assert.That(vm.Breadcrumbs[1]).IsEqualTo(subFolder.DisplayName);
            await Assert.That(vm.TitleText).IsEqualTo(subFolder.DisplayName);
        }
        finally
        {
            WeakReferenceMessenger.Default.UnregisterAll(vm);
        }
    }
}
