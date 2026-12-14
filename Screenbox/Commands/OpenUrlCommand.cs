using System;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.DependencyInjection;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Screenbox.Core.Factories;
using Screenbox.Core.Messages;
using Screenbox.Dialogs;

namespace Screenbox.Commands;

internal sealed partial class OpenUrlCommand : IRelayCommand
{
    public IRelayCommand<Uri>? NextCommand { get; set; }

    private readonly AsyncRelayCommand _asyncCommand;

    public OpenUrlCommand()
    {
        _asyncCommand = new AsyncRelayCommand(OpenUrlAsync);
    }

    public bool CanExecute(object? parameter)
    {
        return _asyncCommand.CanExecute(parameter);
    }

    public void Execute(object? parameter)
    {
        _asyncCommand.Execute(parameter);
    }

    public event EventHandler? CanExecuteChanged;

    public void NotifyCanExecuteChanged()
    {
        CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }

    private async Task OpenUrlAsync()
    {
        Uri? uri = await OpenUrlDialog.GetUrlAsync();
        if (NextCommand is not null)
        {
            NextCommand.Execute(uri);
        }
        else if (uri is not null)
        {
            MediaViewModelFactory mediaFactory = Ioc.Default.GetRequiredService<MediaViewModelFactory>();
            WeakReferenceMessenger.Default.Send(new PlayMediaMessage(mediaFactory.Create(uri)));
        }
    }
}
