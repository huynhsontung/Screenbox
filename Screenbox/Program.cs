using System;
using Screenbox;
using Screenbox.Core.Contexts;
using Screenbox.Core.Services;
using Screenbox.Helpers;
using Windows.ApplicationModel;
using Windows.ApplicationModel.Activation;

public static class Program
{
    private const string SingleInstanceKey = "ScreenboxMain";

    static void Main(string[] args)
    {
        if (DeviceInfoHelper.IsXbox)
        {
            StartApplication();
            return;
        }

        // If the Windows shell indicates a recommended instance, attempt to redirect first.
        // Fall through if the target instance closed/unregistered before redirection completed.
        if (AppInstance.RecommendedInstance is { } recommendedInstance &&
            TryRedirectActivation(recommendedInstance))
        {
            return;
        }

        var generalSettings = new GeneralSettingsContext(new SettingsStorage());
        var registeredInstances = AppInstance.GetInstances();
        IActivatedEventArgs? activatedArgs = AppInstance.GetActivatedEventArgs();
        bool isFileActivated = activatedArgs?.Kind == ActivationKind.File;
        bool isFeatureEnabled = generalSettings.UseMultipleInstances;
        bool shouldOpenNewInstance = isFeatureEnabled && isFileActivated;

        if (!shouldOpenNewInstance)
        {
            foreach (AppInstance registeredInstance in registeredInstances)
            {
                if (TryRedirectActivation(registeredInstance))
                {
                    return;
                }
            }

            // Atomically claim the single-instance key to avoid races on near-simultaneous launches.
            AppInstance instance = AppInstance.FindOrRegisterInstanceForKey(SingleInstanceKey);
            if (instance.IsCurrentInstance)
            {
                StartApplication();
                return;
            }

            if (TryRedirectActivation(instance))
            {
                return;
            }
        }

        // Multi-instance launch, or fallback when all discovered instances failed redirection while closing.
        AppInstance.FindOrRegisterInstanceForKey(Guid.NewGuid().ToString());
        StartApplication();
    }

    private static bool TryRedirectActivation(AppInstance target)
    {
        try
        {
            target.RedirectActivationTo();
            return true;
        }
        catch (Exception)
        {
            // Target instance likely closed or unregistered between discovery and redirection.
            return false;
        }
    }

    private static void StartApplication()
    {
        Windows.UI.Xaml.Application.Start(p =>
        {
            var context = new Windows.System.DispatcherQueueSynchronizationContext(Windows.System.DispatcherQueue.GetForCurrentThread());
            System.Threading.SynchronizationContext.SetSynchronizationContext(context);
            new App();
        });
    }
}
