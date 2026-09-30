namespace YourPOS.Application.Tests.Fakes;

/// <summary>Thread-safe ordered record of pipeline steps observed by the fakes.</summary>
public sealed class StepRecorder
{
    private readonly Lock _gate = new();
    private readonly List<string> _steps = [];

    public IReadOnlyList<string> Steps
    {
        get
        {
            lock (_gate)
            {
                return [.. _steps];
            }
        }
    }

    public void Record(string step)
    {
        lock (_gate)
        {
            _steps.Add(step);
        }
    }
}
