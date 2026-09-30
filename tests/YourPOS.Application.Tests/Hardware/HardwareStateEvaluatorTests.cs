using YourPOS.Application.Abstractions.Hardware;

namespace YourPOS.Application.Tests.Hardware;

public sealed class HardwareStateEvaluatorTests
{
    [Theory]
    // printer, drawer, connection → printer state, drawer state, valid to save (U10 rules 2–3)
    [InlineData(false, false, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Disabled, CashDrawerState.Disabled, true)]
    [InlineData(false, false, CashDrawerConnection.Direct, ReceiptPrinterState.Disabled, CashDrawerState.Disabled, true)]
    [InlineData(true, false, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Enabled, CashDrawerState.Disabled, true)]
    [InlineData(true, false, CashDrawerConnection.Direct, ReceiptPrinterState.Enabled, CashDrawerState.Disabled, true)]
    [InlineData(false, true, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Disabled, CashDrawerState.Misconfigured, false)]
    [InlineData(false, true, CashDrawerConnection.Direct, ReceiptPrinterState.Disabled, CashDrawerState.Enabled, true)]
    [InlineData(true, true, CashDrawerConnection.ThroughReceiptPrinter, ReceiptPrinterState.Enabled, CashDrawerState.Enabled, true)]
    [InlineData(true, true, CashDrawerConnection.Direct, ReceiptPrinterState.Enabled, CashDrawerState.Enabled, true)]
    public void Evaluate_And_IsValidCombination_FollowU10(
        bool printerEnabled,
        bool drawerEnabled,
        CashDrawerConnection connection,
        ReceiptPrinterState expectedPrinter,
        CashDrawerState expectedDrawer,
        bool expectedValid)
    {
        var (printer, drawer) = HardwareStateEvaluator.Evaluate(printerEnabled, drawerEnabled, connection);

        printer.ShouldBe(expectedPrinter);
        drawer.ShouldBe(expectedDrawer);
        HardwareStateEvaluator.IsValidCombination(printerEnabled, drawerEnabled, connection).ShouldBe(expectedValid);
    }

    [Fact]
    public void Misconfigured_IsExactlyTheInvalidCombination()
    {
        foreach (var printer in new[] { false, true })
        {
            foreach (var drawer in new[] { false, true })
            {
                foreach (var connection in Enum.GetValues<CashDrawerConnection>())
                {
                    var misconfigured = HardwareStateEvaluator.Evaluate(printer, drawer, connection).Drawer == CashDrawerState.Misconfigured;
                    misconfigured.ShouldBe(!HardwareStateEvaluator.IsValidCombination(printer, drawer, connection));
                }
            }
        }
    }
}
