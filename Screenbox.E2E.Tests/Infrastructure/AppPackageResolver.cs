using Windows.Management.Deployment;

namespace Screenbox.E2E.Tests.Infrastructure;

/// <summary>
/// Represents a resolved packaged Screenbox installation for E2E testing.
/// </summary>
/// <param name="Aumid">The Application User Model ID used to activate the app.</param>
/// <param name="PackageFamilyName">The package family name used to isolate process lifecycle operations.</param>
public sealed record ResolvedAppPackage(string Aumid, string PackageFamilyName);

/// <summary>
/// Resolves the target Screenbox MSIX package to launch during E2E tests.
/// </summary>
public static class AppPackageResolver
{
    /// <summary>
    /// Name of the environment variable that explicitly overrides the target AUMID.
    /// </summary>
    public const string AumidEnvironmentVariable = "SCREENBOX_E2E_AUMID";

    private static readonly string[] PreferredPackageNames =
    [
        "Screenbox",
        "18496Starpine.Screenbox.Dev"
    ];

    /// <summary>
    /// Resolves the installed Screenbox package in priority order:
    /// <c>SCREENBOX_E2E_AUMID</c>, local Debug (<c>Screenbox</c>), then CI Sideload (<c>18496Starpine.Screenbox.Dev</c>).
    /// </summary>
    /// <returns>The resolved package metadata.</returns>
    /// <exception cref="InvalidOperationException">Thrown when no supported Screenbox package is installed.</exception>
    public static ResolvedAppPackage Resolve()
    {
        string? explicitAumid = Environment.GetEnvironmentVariable(AumidEnvironmentVariable);
        if (!string.IsNullOrWhiteSpace(explicitAumid))
        {
            int separatorIndex = explicitAumid.IndexOf('!');
            if (separatorIndex <= 0)
            {
                throw new InvalidOperationException(
                    $"The '{AumidEnvironmentVariable}' value '{explicitAumid}' is not a valid AUMID (expected '<PackageFamilyName>!<ApplicationId>').");
            }

            string familyName = explicitAumid[..separatorIndex];
            return new ResolvedAppPackage(explicitAumid, familyName);
        }

        var packageManager = new PackageManager();
        var packages = packageManager.FindPackagesForUser(string.Empty).ToList();

        foreach (string preferredName in PreferredPackageNames)
        {
            var match = packages.FirstOrDefault(p =>
                string.Equals(p.Id.Name, preferredName, StringComparison.OrdinalIgnoreCase));

            if (match is not null)
            {
                string familyName = match.Id.FamilyName;
                string aumid = $"{familyName}!App";
                return new ResolvedAppPackage(aumid, familyName);
            }
        }

        throw new InvalidOperationException(
            "No supported Screenbox package ('Screenbox' or '18496Starpine.Screenbox.Dev') is installed for the current user. " +
            $"Deploy Screenbox from Visual Studio or register its AppX manifest, or set '{AumidEnvironmentVariable}'.");
    }
}
