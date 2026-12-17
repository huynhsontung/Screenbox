using System;
using Screenbox.Interop.LibVLC.Core;

namespace Screenbox.Interop.LibVLC;

public sealed partial class MediaPlayer
{
    public const int VLC_SUBTITLE_DEFAULT_FONT_SIZE = 0;
    public const int VLC_SUBTITLE_DEFAULT_RELATIVE_FONT_SIZE = (int)RelativeFontSize.Auto;
    public const int VLC_SUBTITLE_DEFAULT_OPACITY = 255;
    public const int VLC_SUBTITLE_DEFAULT_COLOR = 0x00FFFFFF;
    public const bool VLC_SUBTITLE_DEFAULT_BOLD = false;
    public const int VLC_SUBTITLE_DEFAULT_BACKGROUND_OPACITY = 0;
    public const int VLC_SUBTITLE_DEFAULT_BACKGROUND_COLOR = 0x00000000;
    public const int VLC_SUBTITLE_DEFAULT_OUTLINE_OPACITY = 255;
    public const int VLC_SUBTITLE_DEFAULT_OUTLINE_COLOR = 0x00000000;
    public const int VLC_SUBTITLE_DEFAULT_OUTLINE_THICKNESS = (int)OutlineThickness.Normal;
    public const int VLC_SUBTITLE_DEFAULT_SHADOW_OPACITY = 128;
    public const int VLC_SUBTITLE_DEFAULT_SHADOW_COLOR = 0x00000000;
    public const float VLC_SUBTITLE_DEFAULT_SHADOW_ANGLE = -45.0f;
    public const float VLC_SUBTITLE_DEFAULT_SHADOW_DISTANCE = 0.06f;
    public const int VLC_SUBTITLE_DEFAULT_TEXT_SCALE = 100;
    public const int VLC_SUBTITLE_DEFAULT_MARGIN = 0;

    /// <summary>Sets the VLC subtitle font family variable.</summary>
    public static int LibVLCCoreSubtitleSetFontFamily(IntPtr mediaPlayer, string value)
    {
        ValidateMediaPlayer(mediaPlayer);
        ArgumentNullException.ThrowIfNull(value);
        _ = VlcVariables.Native.CreateGetString(mediaPlayer, "freetype-font");

        return VlcVariables.Native.SetString(mediaPlayer, "freetype-font", value);
    }

    /// <summary>Sets the VLC subtitle monospace font family variable.</summary>
    public static int LibVLCCoreSubtitleSetMonoFontFamily(IntPtr mediaPlayer, string value)
    {
        ValidateMediaPlayer(mediaPlayer);
        ArgumentNullException.ThrowIfNull(value);
        _ = VlcVariables.Native.CreateGetString(mediaPlayer, "freetype-monofont");

        return VlcVariables.Native.SetString(mediaPlayer, "freetype-monofont", value);
    }

    [Obsolete("The 'freetype-fontsize' is obsolete in VLC 4.0.0.")]
    public static int LibVLCCoreSubtitleSetFontSize(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-fontsize");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-fontsize", value);
    }

    [Obsolete("The 'freetype-rel-fontsize' is obsolete in VLC 4.0.0.")]
    public static int LibVLCCoreSubtitleSetFontRelativeSize(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-rel-fontsize");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-rel-fontsize", value);
    }

    /// <summary>Sets the VLC subtitle opacity integer variable.</summary>
    public static int LibVLCCoreSubtitleSetOpacity(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-opacity");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-opacity", value);
    }

    /// <summary>Sets the VLC subtitle color integer variable.</summary>
    public static int LibVLCCoreSubtitleSetColor(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-color");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-color", value);
    }

    /// <summary>Sets the VLC subtitle bold boolean variable.</summary>
    public static bool LibVLCCoreSubtitleSetBold(IntPtr mediaPlayer, bool value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetBool(mediaPlayer, "freetype-bold");

        return VlcVariables.Native.SetBool(mediaPlayer, "freetype-bold", value) == (int)VlcReturnCode.Success;
    }

    /// <summary>Sets the VLC subtitle background opacity integer variable.</summary>
    public static int LibVLCCoreSubtitleSetBackgroundOpacity(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-background-opacity");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-background-opacity", value);
    }

    /// <summary>Sets the VLC subtitle background color integer variable.</summary>
    public static int LibVLCCoreSubtitleSetBackgroundColor(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-background-color");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-background-color", value);
    }

    /// <summary>Sets the VLC subtitle outline opacity integer variable.</summary>
    public static int LibVLCCoreSubtitleSetOutlineOpacity(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-outline-opacity");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-outline-opacity", value);
    }

    /// <summary>Sets the VLC subtitle outline color integer variable.</summary>
    public static int LibVLCCoreSubtitleSetOutlineColor(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-outline-color");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-outline-color", value);
    }

    /// <summary>Sets the VLC subtitle outline thickness integer variable.</summary>
    public static int LibVLCCoreSubtitleSetOutlineThickness(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-outline-thickness");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-outline-thickness", value);
    }

    /// <summary>Sets the VLC subtitle shadow opacity integer variable.</summary>
    public static int LibVLCCoreSubtitleSetShadowOpacity(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-shadow-opacity");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-shadow-opacity", value);
    }

    /// <summary>Sets the VLC subtitle shadow color integer variable.</summary>
    public static int LibVLCCoreSubtitleSetShadowColor(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "freetype-shadow-color");

        return VlcVariables.Native.SetInteger(mediaPlayer, "freetype-shadow-color", value);
    }

    /// <summary>Sets the VLC subtitle shadow angle float variable.</summary>
    public static float LibVLCCoreSubtitleSetShadowAngle(IntPtr mediaPlayer, float value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetFloat(mediaPlayer, "freetype-shadow-angle");

        return VlcVariables.Native.SetFloat(mediaPlayer, "freetype-shadow-angle", value);
    }

    /// <summary>Sets the VLC subtitle shadow distance float variable.</summary>
    public static float LibVLCCoreSubtitleSetShadowDistance(IntPtr mediaPlayer, float value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetFloat(mediaPlayer, "freetype-shadow-distance");

        return VlcVariables.Native.SetFloat(mediaPlayer, "freetype-shadow-distance", value);
    }

    /// <summary>Sets the VLC subtitle text scale integer variable.</summary>
    public static int LibVLCCoreSubtitleSetTextScale(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);
        _ = VlcVariables.Native.CreateGetInteger(mediaPlayer, "sub-text-scale");

        return VlcVariables.Native.SetInteger(mediaPlayer, "sub-text-scale", value);
    }

    /// <summary>Sets the VLC subtitle margin on the media player and existing direct child objects.</summary>
    public static unsafe int LibVLCCoreSubtitleSetMargin(IntPtr mediaPlayer, int value)
    {
        ValidateMediaPlayer(mediaPlayer);

        int result = VlcVariables.Native.SetInteger(mediaPlayer, "sub-margin", value);
        VlcList* children = VlcObjects.Native.VlcListChildren(mediaPlayer);
        if (children is null)
        {
            return result;
        }

        try
        {
            for (int i = 0; i < children->Count; i++)
            {
                IntPtr child = children->Values[i].Address;
                if (child != IntPtr.Zero)
                {
                    VlcVariables.Native.SetInteger(child, "sub-margin", value);
                }
            }
        }
        finally
        {
            VlcObjects.Native.VlcListRelease(children);
        }

        return result;
    }

    private static void ValidateMediaPlayer(IntPtr mediaPlayer)
    {
        if (mediaPlayer == IntPtr.Zero)
        {
            throw new ArgumentNullException(nameof(mediaPlayer));
        }
    }
}
