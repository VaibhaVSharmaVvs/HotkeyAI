namespace Thirdkey.Core;

/// <summary>How many automations are on, in words: "1 automation is on", "2 of 3 automations are on".</summary>
public static class LiveCount
{
    /// <param name="live">How many run when their hotkey is pressed.</param>
    /// <param name="total">How many there are.</param>
    public static string Describe(int live, int total) => (live, total) switch
    {
        (_, 0) => "No automations yet",
        (1, 1) => "1 automation is on",
        _ when live == total => $"{total} automations are on",
        _ => $"{live} of {total} {(total == 1 ? "automation" : "automations")} {(live == 1 || total == 1 ? "is" : "are")} on",
    };
}
