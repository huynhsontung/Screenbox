using System.Collections.Generic;
using System.Linq;
using Screenbox.Core.ViewModels;

namespace Screenbox.Core.Helpers;

[WinRT.GeneratedBindableCustomProperty]
public sealed partial class AlbumMediaGroup :
    List<MediaViewModel>, IGrouping<AlbumViewModel, MediaViewModel>
{
    public AlbumViewModel Key { get; }

    public AlbumMediaGroup(AlbumViewModel key) : base()
    {
        Key = key;
    }

    public AlbumMediaGroup(AlbumViewModel key, IEnumerable<MediaViewModel> list) : base(list)
    {
        Key = key;
    }

    public AlbumMediaGroup(IGrouping<AlbumViewModel, MediaViewModel> group) : base(group)
    {
        Key = group.Key;
    }

    public override string ToString()
    {
        return $"{Key.Year} - {Key.Name}";
    }
}
