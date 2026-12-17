using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Contexts;
using Screenbox.Core.Models;
using Screenbox.Core.Tests.Helpers;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Tests.ViewModels;

/// <summary>Covers what the Cast panel says while it looks for devices.</summary>
public sealed class CastControlViewModelTests
{
    // A real one needs a device that VLC has found.
    private static Renderer CreateRenderer() => (Renderer)RuntimeHelpers.GetUninitializedObject(typeof(Renderer));

    private static CastControlViewModel CreateViewModel()
    {
        DispatcherQueueTestHelper.EnsureDispatcherQueue();
        return new CastControlViewModel(new PlayerContext(), new CastContext(), null!, NullLogger<CastControlViewModel>.Instance);
    }

    [Test]
    public async Task ADeviceFoundAfterTheSearchTimeStillAppears()
    {
        CastControlViewModel vm = CreateViewModel();
        vm.OnSearchTimeUp();
        await Assert.That(vm.HasNoDevices).IsTrue();

        Renderer device = CreateRenderer();
        vm.AddDevice(device);
        await Assert.That(vm.HasNoDevices).IsFalse();
        await Assert.That(vm.HasDevices).IsTrue();

        // Looks again for a while before saying there is nothing.
        vm.RemoveDevice(device);
        await Assert.That(vm.HasDevices).IsFalse();
        await Assert.That(vm.HasNoDevices).IsFalse();
    }

    [Test]
    public async Task NothingIsSaidWhileCastingOrOnceADeviceIsFound()
    {
        CastControlViewModel vm = CreateViewModel();
        vm.AddDevice(CreateRenderer());
        vm.OnSearchTimeUp();
        await Assert.That(vm.HasNoDevices).IsFalse();

        CastControlViewModel casting = CreateViewModel();
        casting.IsCasting = true;
        casting.OnSearchTimeUp();
        await Assert.That(casting.HasNoDevices).IsFalse();
    }
}
