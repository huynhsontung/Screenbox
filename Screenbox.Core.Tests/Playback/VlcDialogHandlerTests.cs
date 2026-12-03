using System;
using System.Threading;
using System.Threading.Tasks;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging.Abstractions;
using Screenbox.Core.Enums;
using Screenbox.Core.Messages;
using Screenbox.Core.Playback;

namespace Screenbox.Core.Tests.Playback;

public class VlcDialogHandlerTests
{
    [Test]
    public async Task HandleErrorAsync_SendsErrorNotificationMessage()
    {
        WeakReferenceMessenger messenger = new();
        NotificationMessage? received = null;
        object recipient = new();
        messenger.Register<NotificationMessage>(recipient, (_, msg) => received = msg);

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleErrorAsync("Playback error", "Unable to open stream");

        await Assert.That(received).IsNotNull();
        await Assert.That(received!.Level).IsEqualTo(NotificationLevel.Error);
        await Assert.That(received.Title).IsEqualTo("Playback error");
        await Assert.That(received.Message).IsEqualTo("Unable to open stream");
    }

    [Test]
    public async Task HandleLoginAsync_PostsCredentials_WhenRecipientRepliesWithCredentials()
    {
        WeakReferenceMessenger messenger = new();
        object recipient = new();
        messenger.Register<LoginDialogRequestMessage>(recipient, (_, msg) =>
            msg.Reply(Task.FromResult<LoginDialogResult?>(new LoginDialogResult("alice", "secret", true))));

        string? postedUser = null;
        string? postedPassword = null;
        bool postedStore = false;
        bool dismissed = false;

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleLoginAsync(
            "Login",
            "Enter credentials",
            "defaultUser",
            true,
            (u, p, s) =>
            {
                postedUser = u;
                postedPassword = p;
                postedStore = s;
            },
            () => dismissed = true,
            CancellationToken.None);

        await Assert.That(postedUser).IsEqualTo("alice");
        await Assert.That(postedPassword).IsEqualTo("secret");
        await Assert.That(postedStore).IsTrue();
        await Assert.That(dismissed).IsFalse();
    }

    [Test]
    public async Task HandleLoginAsync_DismissesDialog_WhenNoRecipientRegistered()
    {
        WeakReferenceMessenger messenger = new();
        bool posted = false;
        bool dismissed = false;

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleLoginAsync(
            "Login",
            "Enter credentials",
            null,
            false,
            (_, _, _) => posted = true,
            () => dismissed = true,
            CancellationToken.None);

        await Assert.That(posted).IsFalse();
        await Assert.That(dismissed).IsTrue();
    }

    [Test]
    public async Task HandleLoginAsync_DismissesDialog_WhenRecipientThrows()
    {
        WeakReferenceMessenger messenger = new();
        object recipient = new();
        messenger.Register<LoginDialogRequestMessage>(recipient, (_, msg) =>
            msg.Reply(Task.FromException<LoginDialogResult?>(new InvalidOperationException("Dialog already open"))));

        bool posted = false;
        bool dismissed = false;

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleLoginAsync(
            "Login",
            "Enter credentials",
            null,
            false,
            (_, _, _) => posted = true,
            () => dismissed = true,
            CancellationToken.None);

        await Assert.That(posted).IsFalse();
        await Assert.That(dismissed).IsTrue();
    }

    [Test]
    public async Task HandleQuestionAsync_PostsPrimaryAndSecondaryActions()
    {
        WeakReferenceMessenger messenger = new();
        object recipient = new();
        QuestionDialogResult nextResult = QuestionDialogResult.Primary;
        messenger.Register<QuestionDialogRequestMessage>(recipient, (_, msg) =>
            msg.Reply(Task.FromResult(nextResult)));

        int? postedAction = null;
        bool dismissed = false;

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleQuestionAsync(
            "Question",
            "Fix index?",
            "Cancel",
            "Fix",
            "Play as is",
            action => postedAction = action,
            () => dismissed = true,
            CancellationToken.None);

        await Assert.That(postedAction).IsEqualTo(1);
        await Assert.That(dismissed).IsFalse();

        nextResult = QuestionDialogResult.Secondary;
        postedAction = null;
        await handler.HandleQuestionAsync(
            "Question",
            "Fix index?",
            "Cancel",
            "Fix",
            "Play as is",
            action => postedAction = action,
            () => dismissed = true,
            CancellationToken.None);

        await Assert.That(postedAction).IsEqualTo(2);
        await Assert.That(dismissed).IsFalse();
    }

    [Test]
    public async Task HandleQuestionAsync_DoesNotDismiss_WhenCancelled()
    {
        WeakReferenceMessenger messenger = new();
        using CancellationTokenSource cts = new();
        object recipient = new();
        messenger.Register<QuestionDialogRequestMessage>(recipient, (_, msg) =>
        {
            cts.Cancel();
            msg.Reply(Task.FromCanceled<QuestionDialogResult>(cts.Token));
        });

        bool posted = false;
        bool dismissed = false;

        VlcDialogHandler handler = new(messenger, NullLogger.Instance);
        await handler.HandleQuestionAsync(
            "Question",
            "Fix index?",
            "Cancel",
            "Fix",
            null,
            _ => posted = true,
            () => dismissed = true,
            cts.Token);

        await Assert.That(posted).IsFalse();
        await Assert.That(dismissed).IsFalse();
    }
}
