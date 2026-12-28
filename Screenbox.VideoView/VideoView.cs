using System;
using System.Numerics;
using System.Runtime.InteropServices;
using LibVLCSharp.Shared;
using SharpGen.Runtime;
using Vortice.Direct3D;
using Vortice.Direct3D11;
using Vortice.DXGI;
using Windows.Graphics.Display;
using Windows.UI.Xaml;
using Windows.UI.Xaml.Controls;

namespace Screenbox.Controls;

public sealed class VideoViewInitializedEventArgs : EventArgs
{
    public string[] SwapChainOptions { get; }

    public VideoViewInitializedEventArgs(string[] swapChainOptions) => SwapChainOptions = swapChainOptions;
}

public partial class VideoView : SwapChainPanel
{
    // Maximum 2D texture width and height for Direct3D 11 Feature Level 11_0 and 11_1
    // (D3D11_REQ_TEXTURE2D_U_OR_V_DIMENSION = 16384, defined in d3d11.h and the Direct3D 11
    // hardware resource limits specification). Swap chain composition buffers are 2D textures
    // and cannot exceed this limit.
    private const int MaxTextureDimension = 16384;

    private ID3D11Device? _d3d11Device;
    private ID3D11DeviceContext? _d3d11Context;
    private IDXGISwapChain1? _swapChain;
    private DisplayInformation? _displayInformation;

    private bool _loaded;
    private bool _isRecreating;
    private static readonly Guid SWAPCHAIN_WIDTH = new("f1b59347-1643-411a-ad6b-c780177a06b6");
    private static readonly Guid SWAPCHAIN_HEIGHT = new("6ea976a0-9d60-4bb7-a5a9-7dd1187fc9bd");
    private static readonly Guid SWAPCHAIN_TRANSFORM = new("8b4c9e21-7f3a-4d62-9c1e-54a83b90e271");
    private static readonly Guid SWAPCHAIN_DISPLAY_COLORSPACE = new("3b7f2c14-9e4a-4d85-b61c-72e8054a91d3");

    public event EventHandler<VideoViewInitializedEventArgs>? Initialized;

    public static readonly DependencyProperty MediaPlayerProperty = DependencyProperty.Register(
        nameof(MediaPlayer), typeof(MediaPlayer), typeof(VideoView), new PropertyMetadata(null));

    /// <summary>
    /// Identifies the <see cref="VideoTransform"/> dependency property.
    /// </summary>
    public static readonly DependencyProperty VideoTransformProperty = DependencyProperty.Register(
        nameof(VideoTransform), typeof(uint), typeof(VideoView), new PropertyMetadata(0u, OnVideoTransformChanged));

    public MediaPlayer? MediaPlayer
    {
        get => (MediaPlayer?)GetValue(MediaPlayerProperty);
        set => SetValue(MediaPlayerProperty, value);
    }

    /// <summary>
    /// Gets or sets the video orientation transform value passed to LibVLC's Direct3D11
    /// swapchain via <c>GUID_SWAPCHAIN_TRANSFORM</c> (matching VLC's <c>video_orientation_t</c>, 0-7).
    /// </summary>
    public uint VideoTransform
    {
        get => (uint)GetValue(VideoTransformProperty);
        set => SetValue(VideoTransformProperty, value);
    }

    public VideoView()
    {
        SizeChanged += (s, e) =>
        {
            if (_loaded)
            {
                TryExecuteUpdate(UpdateSize);
            }
            else
            {
                CreateSwapChain();
            }
        };
        CompositionScaleChanged += (s, e) =>
        {
            if (_loaded)
            {
                TryExecuteUpdate(UpdateScale);
            }
            else
            {
                CreateSwapChain();
            }
        };
        Unloaded += (s, e) => DestroySwapChain();
    }

    private void TryExecuteUpdate(Action updateAction)
    {
        try
        {
            updateAction();
        }
        catch (Exception ex) when (ex is ObjectDisposedException || IsGraphicsException(ex))
        {
            RecoverSwapChain();
        }
    }

    private void RecoverSwapChain()
    {
        if (_isRecreating)
        {
            return;
        }

        _isRecreating = true;
        try
        {
            DestroySwapChain();
            CreateSwapChain();
        }
        finally
        {
            _isRecreating = false;
        }
    }

    private void CreateSwapChain()
    {
        if (!double.IsFinite(ActualWidth) || !double.IsFinite(ActualHeight) ||
            ActualWidth <= 0 || ActualHeight <= 0 ||
            !double.IsFinite(CompositionScaleX) || !double.IsFinite(CompositionScaleY) ||
            CompositionScaleX <= 0 || CompositionScaleY <= 0)
        {
            return;
        }

        uint width = (uint)Math.Clamp(Math.Round(ActualWidth * CompositionScaleX), 1.0, MaxTextureDimension);
        uint height = (uint)Math.Clamp(Math.Round(ActualHeight * CompositionScaleY), 1.0, MaxTextureDimension);

        DestroySwapChain();

        // Attempt hardware device creation first; fall back to WARP (software rasterizer)
        // if hardware initialization fails (e.g. out of video memory, driver crash, or device removed).
        if (!TryInitializeSwapChain(DriverType.Hardware, width, height) &&
            !TryInitializeSwapChain(DriverType.Warp, width, height))
        {
            DestroySwapChain();
        }
    }

    private bool TryInitializeSwapChain(DriverType driverType, uint width, uint height)
    {
        try
        {
            Result result = D3D11.D3D11CreateDevice(
                null,
                driverType,
                DeviceCreationFlags.BgraSupport,
                null!,
                out _d3d11Device,
                out _d3d11Context);

            if (!result.Success || _d3d11Device is null || _d3d11Context is null)
            {
                CleanUpDevice();
                return false;
            }

            using var dxgiDevice = _d3d11Device.QueryInterface<IDXGIDevice1>();
            dxgiDevice.GetAdapter(out IDXGIAdapter adapter);
            using (adapter)
            {
                using var dxgiFactory = adapter.GetParent<IDXGIFactory2>();

                SwapChainDescription1 scd = new()
                {
                    Width = width,
                    Height = height,
                    // Use 10-bit format so DirectFlip/MPO can scan out HDR10 PQ surfaces
                    // without dropping PQ/BT.2020 signaling when UI overlays fade out.
                    Format = Format.R10G10B10A2_UNorm,
                    Stereo = false,
                    SampleDescription = new SampleDescription(1, 0),
                    BufferUsage = Usage.RenderTargetOutput,
                    BufferCount = 2,
                    SwapEffect = SwapEffect.FlipSequential,
                    Scaling = Scaling.Stretch,
                    AlphaMode = AlphaMode.Unspecified
                };

                try
                {
                    _swapChain = dxgiFactory.CreateSwapChainForComposition(_d3d11Device, scd);
                }
                catch (Exception ex) when (IsGraphicsException(ex))
                {
                    scd.Format = Format.B8G8R8A8_UNorm;
                    _swapChain = dxgiFactory.CreateSwapChainForComposition(_d3d11Device, scd);
                }
            }

            dxgiDevice.MaximumFrameLatency = 1;

            this.SetSwapChain(_swapChain.NativePointer);

            _loaded = true;
            AttachDisplayInformation();
            UpdateScale();
            UpdateSize();
            UpdateTransform();
            UpdateDisplayColorSpace();

            string[] options =
            [
                $"--winrt-d3dcontext=0x{_d3d11Context.NativePointer:x}",
                $"--winrt-swapchain=0x{_swapChain.NativePointer:x}"
            ];

            Initialized?.Invoke(this, new VideoViewInitializedEventArgs(options));
            return true;
        }
        catch (Exception ex) when (ex is ObjectDisposedException || IsGraphicsException(ex))
        {
            DestroySwapChain();
            return false;
        }
    }

    private unsafe void UpdateSize()
    {
        if (!_loaded || _swapChain is null)
        {
            return;
        }

        if (!double.IsFinite(ActualWidth) || !double.IsFinite(ActualHeight) ||
            ActualWidth <= 0 || ActualHeight <= 0 ||
            !double.IsFinite(CompositionScaleX) || !double.IsFinite(CompositionScaleY) ||
            CompositionScaleX <= 0 || CompositionScaleY <= 0)
        {
            return;
        }

        int w = (int)Math.Clamp(Math.Round(ActualWidth * CompositionScaleX), 1.0, MaxTextureDimension);
        int h = (int)Math.Clamp(Math.Round(ActualHeight * CompositionScaleY), 1.0, MaxTextureDimension);

        _swapChain.SetPrivateData(SWAPCHAIN_WIDTH, sizeof(int), new IntPtr(&w));
        _swapChain.SetPrivateData(SWAPCHAIN_HEIGHT, sizeof(int), new IntPtr(&h));
    }

    private unsafe void UpdateTransform()
    {
        if (!_loaded || _swapChain is null)
        {
            return;
        }

        uint transform = VideoTransform;
        _swapChain.SetPrivateData(SWAPCHAIN_TRANSFORM, sizeof(uint), new IntPtr(&transform));
    }

    private static void OnVideoTransformChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is VideoView { _loaded: true } videoView)
        {
            videoView.TryExecuteUpdate(videoView.UpdateTransform);
        }
    }

    private void UpdateScale()
    {
        if (!_loaded || _swapChain is null)
        {
            return;
        }

        if (!double.IsFinite(CompositionScaleX) || !double.IsFinite(CompositionScaleY) ||
            CompositionScaleX <= 0 || CompositionScaleY <= 0)
        {
            return;
        }

        using var swapChain2 = _swapChain.QueryInterface<IDXGISwapChain2>();
        if (swapChain2 is not null)
        {
            var matrix = new Matrix3x2(
                1.0f / (float)CompositionScaleX, 0.0f,
                0.0f, 1.0f / (float)CompositionScaleY,
                0.0f, 0.0f
            );
            swapChain2.MatrixTransform = matrix;
        }
    }

    private void DestroySwapChain()
    {
        try
        {
            this.SetSwapChain(IntPtr.Zero);
        }
        catch (Exception ex) when (ex is ObjectDisposedException || IsGraphicsException(ex))
        {
            // Safe to ignore teardown failures after the graphics device is unavailable.
        }

        CleanUpDevice();
    }

    private void AttachDisplayInformation()
    {
        DetachDisplayInformation();

        try
        {
            _displayInformation = DisplayInformation.GetForCurrentView();
            _displayInformation.AdvancedColorInfoChanged += OnAdvancedColorInfoChanged;
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            _displayInformation = null;
        }
    }

    private void DetachDisplayInformation()
    {
        if (_displayInformation is not null)
        {
            _displayInformation.AdvancedColorInfoChanged -= OnAdvancedColorInfoChanged;
            _displayInformation = null;
        }
    }

    private void OnAdvancedColorInfoChanged(DisplayInformation sender, object args)
    {
        if (_loaded)
        {
            TryExecuteUpdate(UpdateDisplayColorSpace);
        }
    }

    private unsafe void UpdateDisplayColorSpace()
    {
        if (!_loaded || _swapChain is null || _displayInformation is null)
        {
            return;
        }

        AdvancedColorInfo? colorInfo;
        try
        {
            colorInfo = _displayInformation.GetAdvancedColorInfo();
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException)
        {
            return;
        }

        uint colorSpace = colorInfo?.CurrentAdvancedColorKind == AdvancedColorKind.HighDynamicRange
            ? (uint)ColorSpaceType.RgbFullG2084NoneP2020
            : (uint)ColorSpaceType.RgbFullG22NoneP709;

        _swapChain.SetPrivateData(SWAPCHAIN_DISPLAY_COLORSPACE, sizeof(uint), new IntPtr(&colorSpace));
    }

    private void CleanUpDevice()
    {
        DetachDisplayInformation();

        _swapChain?.Dispose();
        _d3d11Context?.Dispose();
        _d3d11Device?.Dispose();

        _swapChain = null;
        _d3d11Context = null;
        _d3d11Device = null;
        _loaded = false;
    }

    private static bool IsGraphicsException(Exception ex)
    {
        return ex is SharpGenException or COMException or OutOfMemoryException;
    }
}
