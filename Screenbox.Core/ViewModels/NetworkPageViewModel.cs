using System.Collections.Generic;
using System.Linq;
using CommunityToolkit.Mvvm.ComponentModel;
using Windows.Storage;

namespace Screenbox.Core.ViewModels;

public sealed partial class NetworkPageViewModel : ObservableRecipient
{
    [ObservableProperty] public partial string TitleText { get; set; }

    [ObservableProperty] public partial IReadOnlyList<string> Breadcrumbs { get; set; } = [];

    public NetworkPageViewModel()
    {
        TitleText = string.Empty;
    }

    public void OnNavigatedTo(object? parameter)
    {
        switch (parameter)
        {
            case NavigationMetadata { Parameter: IReadOnlyList<StorageFolder> crumbs }:
                UpdateBreadcrumbs(crumbs);
                break;
            case IReadOnlyList<StorageFolder> crumbs:
                UpdateBreadcrumbs(crumbs);
                break;
        }
    }

    private void UpdateBreadcrumbs(IReadOnlyList<StorageFolder>? crumbs)
    {
        if (crumbs == null)
        {
            Breadcrumbs = [];
            return;
        }

        TitleText = crumbs.LastOrDefault()?.DisplayName ?? string.Empty;
        Breadcrumbs = crumbs.Select(static folder => folder.DisplayName).ToArray();
    }
}
