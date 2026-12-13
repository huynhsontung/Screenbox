using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.Logging;
using Screenbox.Core.Helpers;
using Screenbox.Core.MediaSources;
using Screenbox.Core.Services;
using Screenbox.Core.ViewModels;
using Screenbox.Helpers;
using Windows.Storage;
using Windows.System;

namespace Screenbox.Commands;

/// <summary>
/// Represents a command that opens a media file with an external application
/// using the system Open With dialog.
/// </summary>
internal sealed partial class OpenWithCommand : IRelayCommand<MediaViewModel>
{
    public event EventHandler? CanExecuteChanged;

    private readonly AsyncRelayCommand<MediaViewModel> _asyncCommand;
    private readonly ILogger<OpenWithCommand> _logger;

    public OpenWithCommand()
    {
        _logger = DefaultLogging.CreateLogger<OpenWithCommand>();
        _asyncCommand = new AsyncRelayCommand<MediaViewModel>(OpenWithAsync);
        _asyncCommand.CanExecuteChanged += (_, _) => NotifyCanExecuteChanged();
    }

    /// <inheritdoc/>
    public bool CanExecute(MediaViewModel? parameter)
    {
        return !DeviceInfoHelper.IsXbox &&
            (parameter?.Source is IFileMediaSource
            || (parameter?.IsFromLibrary == true
            && _asyncCommand.CanExecute(parameter)));
    }

    /// <inheritdoc/>
    public bool CanExecute(object? parameter)
    {
        return parameter is MediaViewModel media && CanExecute(media);
    }

    /// <inheritdoc/>
    public void Execute(MediaViewModel? parameter)
    {
        if (parameter is null) return;
        _asyncCommand.Execute(parameter);
    }

    /// <inheritdoc/>
    public void Execute(object? parameter)
    {
        if (parameter is MediaViewModel media)
        {
            Execute(media);
        }
    }

    /// <inheritdoc/>
    public void NotifyCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task OpenWithAsync(MediaViewModel? parameter)
    {
        if (DeviceInfoHelper.IsXbox || parameter == null)
            return;

        StorageFile? file = null;
        if (parameter.Source is IFileMediaSource fileSource)
        {
            var filesService = Ioc.Default.GetRequiredService<IFilesService>();
            file = await filesService.ResolveFileAsync(fileSource);
        }

        if (file == null)
            return;

        try
        {
            LauncherOptions options = new()
            {
                DisplayApplicationPicker = true
            };

            bool success = await Launcher.LaunchFileAsync(file, options);
            if (!success)
            {
                _logger.LogWarning("Failed to open file with an external application because no application was selected or available.");
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to open file of type '{FileType}' with an external application.", file.FileType);
        }
    }
}
