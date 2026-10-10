using Microsoft.Extensions.Time.Testing;
using YourPOS.Presentation.Errors;

namespace YourPOS.Presentation.Tests.Errors;

public sealed class RepeatedExceptionDetectorTests
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2026, 10, 6, 9, 0, 0, TimeSpan.Zero));

    [Fact]
    public void RecordAndCheck_ThirdSameExceptionWithinWindow_ReturnsTrue()
    {
        var detector = new RepeatedExceptionDetector(_time);

        detector.RecordAndCheck(new InvalidOperationException("boom")).ShouldBeFalse();
        _time.Advance(TimeSpan.FromSeconds(4));
        detector.RecordAndCheck(new InvalidOperationException("boom")).ShouldBeFalse();
        _time.Advance(TimeSpan.FromSeconds(4));
        detector.RecordAndCheck(new InvalidOperationException("boom")).ShouldBeTrue();
    }

    [Fact]
    public void RecordAndCheck_OccurrencesOutsideWindow_AreForgotten()
    {
        var detector = new RepeatedExceptionDetector(_time);

        detector.RecordAndCheck(new InvalidOperationException("boom"));
        detector.RecordAndCheck(new InvalidOperationException("boom"));
        _time.Advance(RepeatedExceptionDetector.Window + TimeSpan.FromSeconds(1));

        detector.RecordAndCheck(new InvalidOperationException("boom")).ShouldBeFalse();
    }

    [Fact]
    public void RecordAndCheck_DifferentMessagesOrTypes_AreCountedSeparately()
    {
        var detector = new RepeatedExceptionDetector(_time);

        detector.RecordAndCheck(new InvalidOperationException("a")).ShouldBeFalse();
        detector.RecordAndCheck(new InvalidOperationException("b")).ShouldBeFalse();
        detector.RecordAndCheck(new ArgumentException("a")).ShouldBeFalse();
        detector.RecordAndCheck(new InvalidOperationException("a")).ShouldBeFalse();
        detector.RecordAndCheck(new InvalidOperationException("a")).ShouldBeTrue();
    }
}
