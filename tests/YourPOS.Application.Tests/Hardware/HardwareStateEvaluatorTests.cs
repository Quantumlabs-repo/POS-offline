using YourPOS.Application.Abstractions.Hardware;
using S = YourPOS.Application.Abstractions.Hardware.DeviceSettingsStatus;
using static YourPOS.Application.Abstractions.Hardware.HardwareCapabilityState;
using static YourPOS.Application.Abstractions.Hardware.HardwareIssue;

namespace YourPOS.Application.Tests.Hardware;

public sealed class HardwareStateEvaluatorTests
{
    private const CashDrawerConnection Through = CashDrawerConnection.ThroughReceiptPrinter;
    private const CashDrawerConnection Direct = CashDrawerConnection.Direct;

    [Theory]
    // printer settings, drawer settings, connection → printer (state, issue), drawer (state, issue)   (U10, U15)
    [InlineData(S.Disabled, S.Disabled, Through, HardwareCapabilityState.Disabled, None, HardwareCapabilityState.Disabled, None)]
    [InlineData(S.Valid, S.Disabled, Through, Ready, None, HardwareCapabilityState.Disabled, None)]
    [InlineData(S.Valid, S.Valid, Through, Ready, None, Ready, None)]
    [InlineData(S.Disabled, S.Valid, Direct, HardwareCapabilityState.Disabled, None, Ready, None)]
    [InlineData(S.Valid, S.Valid, Direct, Ready, None, Ready, None)]
    [InlineData(S.Disabled, S.Valid, Through, HardwareCapabilityState.Disabled, None, ConfigurationError, DrawerRequiresPrinter)]
    [InlineData(S.Invalid, S.Disabled, Through, ConfigurationError, InvalidSettings, HardwareCapabilityState.Disabled, None)]
    [InlineData(S.Valid, S.Invalid, Through, Ready, None, ConfigurationError, InvalidSettings)]
    [InlineData(S.Invalid, S.Valid, Through, ConfigurationError, InvalidSettings, Unavailable, ReceiptPrinterNotReady)]
    [InlineData(S.Invalid, S.Valid, Direct, ConfigurationError, InvalidSettings, Ready, None)]
    [InlineData(S.Unreadable, S.Unreadable, Through, ConfigurationError, SettingsFileUnreadable, ConfigurationError, SettingsFileUnreadable)]
    public void Evaluate_follows_U10_and_U15(
        DeviceSettingsStatus printerSettings,
        DeviceSettingsStatus drawerSettings,
        CashDrawerConnection connection,
        HardwareCapabilityState printerState,
        HardwareIssue printerIssue,
        HardwareCapabilityState drawerState,
        HardwareIssue drawerIssue)
    {
        var (printer, drawer) = HardwareStateEvaluator.Evaluate(new HardwareStateInput(printerSettings, drawerSettings, connection));

        printer.ShouldBe(new HardwareCapability(printerState, printerIssue));
        drawer.ShouldBe(new HardwareCapability(drawerState, drawerIssue));
    }

    [Fact]
    public void An_unresponsive_printer_is_Unavailable_and_takes_a_through_printer_drawer_with_it()
    {
        var (printer, drawer) = HardwareStateEvaluator.Evaluate(new HardwareStateInput(S.Valid, S.Valid, Through, ReceiptPrinterResponding: false));

        printer.ShouldBe(HardwareCapability.Unavailable(DeviceNotResponding));
        drawer.ShouldBe(HardwareCapability.Unavailable(ReceiptPrinterNotReady));
    }

    [Fact]
    public void A_direct_drawer_is_independent_of_the_printer()
    {
        var (printer, drawer) = HardwareStateEvaluator.Evaluate(new HardwareStateInput(S.Valid, S.Valid, Direct, ReceiptPrinterResponding: false));
        printer.State.ShouldBe(Unavailable);
        drawer.ShouldBe(HardwareCapability.Ready);

        (_, drawer) = HardwareStateEvaluator.Evaluate(new HardwareStateInput(S.Valid, S.Valid, Direct, CashDrawerResponding: false));
        drawer.ShouldBe(HardwareCapability.Unavailable(DeviceNotResponding));
    }

    [Fact]
    public void Disabled_devices_never_need_attention_and_only_Ready_allows_actions()
    {
        foreach (var input in AllInputs())
        {
            var (printer, drawer) = HardwareStateEvaluator.Evaluate(input);
            foreach (var capability in new[] { printer, drawer })
            {
                capability.IsReady.ShouldBe(capability.State == Ready);
                capability.NeedsAttention.ShouldBe(capability.State is ConfigurationError or Unavailable);
                (capability.Issue == None).ShouldBe(capability.State is HardwareCapabilityState.Disabled or Ready);
            }

            if (input.ReceiptPrinter == S.Disabled)
            {
                printer.ShouldBe(HardwareCapability.Disabled);
            }

            if (input.CashDrawer == S.Disabled)
            {
                drawer.ShouldBe(HardwareCapability.Disabled);
            }
        }
    }

    [Fact]
    public void DrawerRequiresPrinter_state_is_exactly_the_invalid_save_combination()
    {
        foreach (var printerOn in new[] { false, true })
        {
            foreach (var drawerOn in new[] { false, true })
            {
                foreach (var connection in Enum.GetValues<CashDrawerConnection>())
                {
                    var input = new HardwareStateInput(printerOn ? S.Valid : S.Disabled, drawerOn ? S.Valid : S.Disabled, connection);
                    var requiresPrinter = HardwareStateEvaluator.Evaluate(input).Drawer.Issue == DrawerRequiresPrinter;
                    requiresPrinter.ShouldBe(!HardwareStateEvaluator.IsValidCombination(printerOn, drawerOn, connection));
                }
            }
        }
    }

    /// <summary>Every input combination, shared with the resource coverage test.</summary>
    internal static IEnumerable<HardwareStateInput> AllInputs()
    {
        foreach (var printer in Enum.GetValues<DeviceSettingsStatus>())
        {
            foreach (var drawer in Enum.GetValues<DeviceSettingsStatus>())
            {
                foreach (var connection in Enum.GetValues<CashDrawerConnection>())
                {
                    foreach (var printerResponding in new[] { false, true })
                    {
                        foreach (var drawerResponding in new[] { false, true })
                        {
                            yield return new HardwareStateInput(printer, drawer, connection, printerResponding, drawerResponding);
                        }
                    }
                }
            }
        }
    }
}
