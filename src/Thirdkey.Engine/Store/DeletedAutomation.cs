namespace Thirdkey.Engine.Store;

/// <summary>Everything needed to put a deleted automation back as it was.</summary>
/// <param name="FileName">Its file name.</param>
/// <param name="Path">Where it was.</param>
/// <param name="Content">The file, byte for byte.</param>
/// <param name="ApprovedHash">The hash its approval was for, or null if it had none.</param>
/// <param name="WasEnabled">Whether it was switched on.</param>
/// <param name="Health">What the person had said about it, if anything.</param>
public sealed record DeletedAutomation(
    string FileName,
    string Path,
    byte[] Content,
    string? ApprovedHash,
    bool WasEnabled,
    HealthRecord? Health);
