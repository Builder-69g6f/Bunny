namespace Bunny.Core;

public enum GestureAction { None, StartHold, StartToggle, Stop }

public sealed class HotkeyGesture
{
    private enum Phase { Idle, FirstPress, WaitingSecond, Holding, Toggle, Stopping }
    private Phase phase;
    private bool pressed;
    private long deadline;

    public const int HoldMilliseconds = 350;
    public const int DoubleTapMilliseconds = 300;
    public long? Deadline => phase is Phase.FirstPress or Phase.WaitingSecond ? deadline : null;
    public bool CanYieldToNativeChord => phase == Phase.FirstPress;
    public bool WaitingForSecondTap => phase == Phase.WaitingSecond;
    public bool Active => phase is Phase.Holding or Phase.Toggle;

    public GestureAction Press(long now, bool recording)
    {
        if (pressed)
            return GestureAction.None;
        pressed = true;
        if (recording || phase == Phase.Toggle)
        {
            phase = Phase.Stopping;
            return GestureAction.Stop;
        }
        if (phase == Phase.WaitingSecond && now < deadline)
        {
            phase = Phase.Toggle;
            return GestureAction.StartToggle;
        }
        phase = Phase.FirstPress;
        deadline = now + HoldMilliseconds;
        return GestureAction.None;
    }

    public GestureAction Release(long now)
    {
        if (!pressed)
            return GestureAction.None;
        pressed = false;
        if (phase == Phase.FirstPress)
        {
            phase = Phase.WaitingSecond;
            deadline = now + DoubleTapMilliseconds;
        }
        else if (phase == Phase.Holding)
        {
            phase = Phase.Idle;
            return GestureAction.Stop;
        }
        else if (phase == Phase.Stopping)
            phase = Phase.Idle;
        return GestureAction.None;
    }

    public GestureAction Tick(long now)
    {
        if (now < deadline)
            return GestureAction.None;
        if (phase == Phase.FirstPress && pressed)
        {
            phase = Phase.Holding;
            return GestureAction.StartHold;
        }
        if (phase == Phase.WaitingSecond)
            phase = Phase.Idle;
        return GestureAction.None;
    }

    public void Reset()
    {
        phase = Phase.Idle;
        pressed = false;
    }
}
