using System;
using System.Collections.Generic;
using Windows.Media.Core;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Data;

namespace Screenbox.Converters;

public sealed partial class ChapterTitleConverter : DependencyObject, IValueConverter
{
    public static readonly DependencyProperty ChaptersProperty = DependencyProperty.Register(
        nameof(Chapters),
        typeof(IReadOnlyList<ChapterCue>),
        typeof(ChapterTitleConverter),
        new PropertyMetadata(null));

    public IReadOnlyList<ChapterCue>? Chapters
    {
        get => (IReadOnlyList<ChapterCue>?)GetValue(ChaptersProperty);
        set => SetValue(ChaptersProperty, value);
    }

    /// <summary>
    /// Gets a display-ready title for the specified chapter cue.
    /// </summary>
    /// <param name="chapterCue">The chapter cue for which to get the title.</param>
    /// <param name="chapters">The list of chapter cues.</param>
    /// <returns>
    /// The chapter title with leading whitespace removed if available; otherwise,
    /// a fallback title derived from the chapter index.
    /// </returns>
    public static string GetChapterTitle(ChapterCue? chapterCue, IReadOnlyList<ChapterCue>? chapters)
    {
        if (chapterCue is null) return string.Empty;
        if (!string.IsNullOrWhiteSpace(chapterCue.Title) || chapters is null)
            return chapterCue.Title.TrimStart();

        int index = -1;
        for (int i = 0; i < chapters.Count; i++)
        {
            if (EqualityComparer<ChapterCue>.Default.Equals(chapters[i], chapterCue))
            {
                index = i;
                break;
            }
        }

        return Strings.Resources.ChapterName(index + 1);
    }

    [DynamicWindowsRuntimeCast(typeof(ChapterCue))]
    public object Convert(object value, Type targetType, object parameter, string language)
    {
        return value is not ChapterCue chapter
            ? DependencyProperty.UnsetValue
            : GetChapterTitle(chapter, Chapters);
    }

    public object ConvertBack(object value, Type targetType, object parameter, string language)
    {
        throw new NotImplementedException();
    }
}
