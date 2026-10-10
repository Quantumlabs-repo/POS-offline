using YourPOS.Presentation.Dialogs;
using YourPOS.Presentation.Localization;

namespace YourPOS.Presentation.Tests.Dialogs;

public sealed class DialogServiceTests
{
    private static CancellationToken Ct => TestContext.Current.CancellationToken;

    private static ConfirmRequest Confirm(ConfirmKind kind = ConfirmKind.Normal)
        => new(LocalizedText.Of("T"), LocalizedText.Of("M"), LocalizedText.Of("Yes"), LocalizedText.Of("No"), kind);

    [Fact]
    public async Task Confirm_ReturnsTrueWhenConfirmed_FalseWhenDeclinedOrCancelled()
    {
        var host = new DialogHostViewModel();
        var service = new DialogService(host);

        var confirmed = service.ConfirmAsync(Confirm(), Ct);
        host.Current.ShouldBeOfType<ConfirmDialogViewModel>().ConfirmCommand.Execute(null);
        (await confirmed).ShouldBeTrue();

        var declined = service.ConfirmAsync(Confirm(), Ct);
        ((ConfirmDialogViewModel)host.Current!).DeclineCommand.Execute(null);
        (await declined).ShouldBeFalse();

        var escaped = service.ConfirmAsync(Confirm(), Ct);
        host.Current!.Cancel();
        (await escaped).ShouldBeFalse();
        host.IsDialogOpen.ShouldBeFalse();
    }

    [Fact]
    public void DestructiveConfirm_MakesTheSafeOptionTheDefault()
    {
        var host = new DialogHostViewModel();
        var service = new DialogService(host);

        _ = service.ConfirmAsync(Confirm(ConfirmKind.Destructive), Ct);
        host.Current!.DefaultIsSafe.ShouldBeTrue();
        host.Current.Cancel();

        _ = service.ConfirmAsync(Confirm(), Ct);
        host.Current!.DefaultIsSafe.ShouldBeFalse();
    }

    [Fact]
    public async Task Dialogs_NeverStack_AndOpenInFifoOrder()
    {
        var host = new DialogHostViewModel();
        var service = new DialogService(host);

        var first = service.ConfirmAsync(Confirm(), Ct);
        var second = service.ConfirmAsync(Confirm(), Ct);
        var third = service.ConfirmAsync(Confirm(), Ct);

        host.WaitingCount.ShouldBe(2);
        var firstVm = host.Current;
        ((ConfirmDialogViewModel)host.Current!).ConfirmCommand.Execute(null);
        host.Current.ShouldNotBeSameAs(firstVm);
        host.WaitingCount.ShouldBe(1);
        ((ConfirmDialogViewModel)host.Current!).DeclineCommand.Execute(null);
        ((ConfirmDialogViewModel)host.Current!).ConfirmCommand.Execute(null);

        (await first).ShouldBeTrue();
        (await second).ShouldBeFalse();
        (await third).ShouldBeTrue();
        host.IsDialogOpen.ShouldBeFalse();
        service.IsDialogOpen.ShouldBeFalse();
    }

    [Fact]
    public async Task Prompt_ValidatesBeforeClosing_AndReturnsTheText()
    {
        var host = new DialogHostViewModel();
        var service = new DialogService(host);
        var result = service.PromptAsync(new PromptRequest(
            LocalizedText.Of("T"), LocalizedText.Of("L"), LocalizedText.Of("OK"), LocalizedText.Of("Cancel"),
            Validate: text => string.IsNullOrWhiteSpace(text) ? LocalizedText.Of("Required") : null), Ct);
        var prompt = host.Current.ShouldBeOfType<PromptDialogViewModel>();

        prompt.SubmitCommand.Execute(null);
        prompt.HasError.ShouldBeTrue();
        prompt.Error!.Key.ShouldBe("Required");
        host.IsDialogOpen.ShouldBeTrue();

        prompt.Text = "Milk";
        prompt.HasError.ShouldBeFalse();
        prompt.SubmitCommand.Execute(null);

        (await result).ShouldBe("Milk");
    }

    [Fact]
    public async Task Prompt_Cancel_ReturnsNull()
    {
        var host = new DialogHostViewModel();
        var result = new DialogService(host).PromptAsync(new PromptRequest(
            LocalizedText.Of("T"), LocalizedText.Of("L"), LocalizedText.Of("OK"), LocalizedText.Of("Cancel"), InitialValue: "x"), Ct);

        ((PromptDialogViewModel)host.Current!).DismissCommand.Execute(null);

        (await result).ShouldBeNull();
    }

    [Fact]
    public async Task CancellationToken_CancelsTheDialog()
    {
        var host = new DialogHostViewModel();
        using var cts = new CancellationTokenSource();
        var result = new DialogService(host).ConfirmAsync(Confirm(), cts.Token);

        await cts.CancelAsync();

        (await result).ShouldBeFalse();
        host.IsDialogOpen.ShouldBeFalse();
    }

    [Fact]
    public void ClosingTwice_IsIgnored()
    {
        var host = new DialogHostViewModel();
        _ = new DialogService(host).ConfirmAsync(Confirm(), Ct);
        var dialog = (ConfirmDialogViewModel)host.Current!;

        dialog.ConfirmCommand.Execute(null);
        dialog.DeclineCommand.Execute(null);

        dialog.IsClosed.ShouldBeTrue();
        host.IsDialogOpen.ShouldBeFalse();
    }
}
