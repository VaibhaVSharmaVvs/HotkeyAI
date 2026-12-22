using System.Buffers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Thirdkey.Core;
using Thirdkey.Core.Dsl;
using Thirdkey.Core.Json;
using Thirdkey.Core.Policy;

namespace Thirdkey.Engine.Store;

/// <summary>Whether the user has seen and approved this exact plan.</summary>
public enum ApprovalStatus
{
    /// <summary>Approved, and unchanged since.</summary>
    Approved,

    /// <summary>Never seen before.</summary>
    New,

    /// <summary>Approved once, but the file has changed since.</summary>
    Changed,
}

/// <summary>An automation as found on disk.</summary>
/// <param name="FileName">File name, which is the automation's identity.</param>
/// <param name="Path">Full path.</param>
/// <param name="Plan">The parsed plan, or null if it did not validate.</param>
/// <param name="Status">Approval state.</param>
/// <param name="Validation">Result of both validation layers.</param>
/// <param name="ContentHash">SHA-256 of the file, which is what approval is granted against.</param>
/// <param name="IsEnabled">Whether the user has this one switched on.</param>
/// <param name="Health">Whether a person has confirmed it does what they meant.</param>
/// <param name="HealthNote">What the user said was wrong, when they said it was.</param>
public sealed record StoredAutomation(
    string FileName,
    string Path,
    Automation? Plan,
    ApprovalStatus Status,
    ValidationResult Validation,
    string ContentHash,
    bool IsEnabled = true,
    AutomationHealth Health = AutomationHealth.Untested,
    string? HealthNote = null)
{
    /// <summary>
    /// Whether this automation may have a hotkey registered and be allowed to run.
    /// </summary>
    /// <remarks>
    /// Every condition, always. An unapproved plan is inert no matter how valid it is, an
    /// approved plan that no longer validates is inert no matter how trusted it was, and one the
    /// user has switched off is inert regardless of both.
    /// </remarks>
    public bool IsRunnable =>
        IsEnabled && Status == ApprovalStatus.Approved && Validation.IsValid && Plan is not null;

    /// <summary>Why it is not runnable, phrased for the user.</summary>
    /// <remarks>
    /// "Turned off" is reported ahead of anything else, because it is the user's own decision and
    /// the one thing here they can undo with a single click. Telling someone their automation is
    /// unapproved when in fact they switched it off themselves sends them to the wrong control.
    /// </remarks>
    public string? Blocker => !IsEnabled
        ? "turned off"
        : Status switch
        {
            ApprovalStatus.New => "new — review the plan and approve it before it can run",
            ApprovalStatus.Changed =>
                "changed since you approved it — review the new plan and approve it again",
            _ when !Validation.IsValid => $"invalid — {Validation.Errors.Count} problem(s)",
            _ => null,
        };
}

/// <summary>
/// Which automations the user has switched off.
/// </summary>
/// <remarks>
/// Separate from approval storage, and deliberately not protected. Disabling is a convenience,
/// not a security control: an attacker who could flip a name out of this set would still be
/// facing an automation the user had already read and approved, and one who can write to this
/// file can write to the automations folder anyway — where approval, which <i>is</i> the control,
/// still stands in the way.
/// </remarks>
public interface IDisabledStorage
{
    /// <summary>File names the user has switched off.</summary>
    IReadOnlySet<string> Read();

    void Write(IReadOnlySet<string> disabled);
}

/// <summary>Where approvals are kept. Implemented against DPAPI on Windows.</summary>
public interface IApprovalStorage
{
    /// <summary>File name to the content hash that was approved.</summary>
    IReadOnlyDictionary<string, string> Read();

    void Write(IReadOnlyDictionary<string, string> approvals);
}

/// <summary>
/// Loads automations from disk and decides which are allowed to run.
/// </summary>
/// <remarks>
/// <para>
/// Safety control 4, and the resolution of a genuine conflict. Signing automation files and
/// refusing tampered ones is right against a dropper that writes JSON into the folder — but
/// under V1's authoring model, <i>every</i> file the user legitimately writes is unsigned, so
/// enforcing that naively would make the intended workflow indistinguishable from an attack.
/// </para>
/// <para>
/// So nothing is refused. An unknown or changed plan is loaded and left <b>inert</b>: no hotkey
/// is registered for it and it cannot run until a person has read the rendered plan and
/// approved it. Approval is granted against the file's content hash, so a later edit reverts it
/// to inert automatically.
/// </para>
/// <para>
/// <b>What this does not do.</b> Approvals are protected at user scope, so malware already
/// running as this user could in principle read the same secret and forge an approval. This
/// raises the bar rather than closing the door — the control that actually matters is that a
/// human sees the plan before anything runs, and that survives regardless.
/// </para>
/// </remarks>
public sealed class AutomationStore(
    IApprovalStorage approvals,
    PolicyOptions? policy = null,
    IDisabledStorage? disabled = null,
    IHealthStorage? health = null)
{
    private readonly PolicyOptions policy = policy ?? PolicyOptions.Default;

    /// <summary>Read every automation in a directory and classify it.</summary>
    public IReadOnlyList<StoredAutomation> Load(string directory)
    {
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var approved = approvals.Read();
        var off = disabled?.Read() ?? new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var verdicts = health?.Read()
            ?? new Dictionary<string, HealthRecord>(StringComparer.OrdinalIgnoreCase);

        var found = new List<StoredAutomation>();

        foreach (var path in Directory.EnumerateFiles(directory, "*.json").Order(StringComparer.Ordinal))
        {
            found.Add(Classify(path, approved, off, verdicts));
        }

        return found;
    }

    /// <summary>Record that the user approved this exact content.</summary>
    public void Approve(StoredAutomation automation)
    {
        ArgumentNullException.ThrowIfNull(automation);

        var updated = new Dictionary<string, string>(approvals.Read(), StringComparer.OrdinalIgnoreCase)
        {
            [automation.FileName] = automation.ContentHash,
        };

        approvals.Write(updated);
    }

    /// <summary>
    /// Save a plan built in the in-app builder, and approve exactly the content written.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Save-is-approval, builder path only</b> (<c>PLAN.md</c> control 4). The user
    /// has just built and read this automation in the app's own form, with its preview beside it,
    /// so signing it on save is honest; asking them to approve their own form a second time would
    /// train exactly the click-through that makes the approval prompt worthless. This is a change
    /// to how safety control 4 is worded, kept in this one method so it can be reviewed or
    /// reverted in isolation. Every other way in — a pasted plan, the folder watcher, the CLI —
    /// still goes through <see cref="Approve"/> after a person reads the preview, exactly as before.
    /// </para>
    /// <para>
    /// Approval is recorded against the hash of the content this method wrote, never against a
    /// re-read of the file. Anything that rewrites the file afterwards — the dropper this gate
    /// exists to stop — produces different content, which classifies as changed and stays inert.
    /// </para>
    /// <para>
    /// Version history needs nothing extra: the agent captures a version whenever it reloads and
    /// finds new content, as it does for any other write.
    /// </para>
    /// </remarks>
    /// <param name="directory">The automations folder.</param>
    /// <param name="fileName">A bare file name ending in <c>.json</c>.</param>
    /// <param name="content">The compiled plan, exactly as it should be on disk.</param>
    /// <param name="replaceExisting">
    /// True to overwrite an existing automation (editing it), false to create a new one. Each
    /// refuses the other case, so an edit cannot silently create a file and a new automation
    /// cannot silently overwrite one.
    /// </param>
    /// <param name="expectedHash">
    /// Required when replacing: the <see cref="HashOf"/> of the file as it was when the builder
    /// opened it (<see cref="StoredAutomation.ContentHash"/>). If the file on disk no longer has
    /// that hash — edited by hand, by another tool, or by a second builder window while this one
    /// was open — nothing is written. Overwriting it would silently throw that change away, and
    /// approve the builder's version over a change the user never saw. Ignored when creating.
    /// </param>
    /// <returns>Null on success, or why nothing was saved.</returns>
    public string? SaveFromBuilderAndApprove(
        string directory, string fileName, string content, bool replaceExisting, string? expectedHash = null)
    {
        if (replaceExisting && string.IsNullOrEmpty(expectedHash))
        {
            throw new ArgumentException(
                "Replacing an automation needs the hash it had when it was opened.", nameof(expectedHash));
        }

        ArgumentNullException.ThrowIfNull(directory);
        ArgumentNullException.ThrowIfNull(content);

        if (!IsPlainWindowsFileName(fileName)
            || !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{fileName}\" is not a valid automation file name.";
        }

        var validation = PlanValidator.Validate(content, this.policy);
        if (!validation.IsValid)
        {
            return string.Join(Environment.NewLine, validation.Errors.Take(5).Select(e => e.ToString()));
        }

        var path = Path.Combine(directory, fileName);
        var exists = File.Exists(path);

        if (replaceExisting && !exists)
        {
            return $"{fileName} is no longer in the automations folder.";
        }

        if (!replaceExisting && exists)
        {
            return $"{fileName} already exists. Give the automation a different name.";
        }

        var written = content.Trim() + Environment.NewLine;

        try
        {
            if (replaceExisting)
            {
                // Check and write under one exclusive handle, so nothing can change the file
                // between reading it and overwriting it.
                using var stream = new FileStream(path, FileMode.Open, FileAccess.ReadWrite, FileShare.None);
                string current;

                using (var reader = new StreamReader(stream, Encoding.UTF8, detectEncodingFromByteOrderMarks: true, leaveOpen: true))
                {
                    current = reader.ReadToEnd();
                }

                if (!string.Equals(HashOf(current), expectedHash, StringComparison.Ordinal))
                {
                    return $"{fileName} was changed outside the builder after you opened it. Nothing was "
                        + "saved, so that change is kept. Go back and open it again to see it, then "
                        + "make your edits on top of it.";
                }

                stream.SetLength(0);

                using var writer = new StreamWriter(stream, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
                writer.Write(written);
            }
            else
            {
                Directory.CreateDirectory(directory);
                File.WriteAllText(path, written);
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not save {fileName}: {ex.Message}";
        }

        try
        {
            var updated = new Dictionary<string, string>(approvals.Read(), StringComparer.OrdinalIgnoreCase)
            {
                [fileName] = HashOf(written),
            };

            approvals.Write(updated);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // The file is written but not approved, which is the safe side: it loads inert, and
            // the ordinary approval flow can still approve it.
            return $"Saved {fileName}, but its approval could not be recorded ({ex.Message}). "
                 + "It will not run until you approve it.";
        }

        return null;
    }

    /// <summary>
    /// Characters Windows refuses in a file name. Explicit rather than
    /// <c>Path.GetInvalidFileNameChars()</c>, which on Linux is only NUL and '/', so the Linux CI
    /// run would accept names a Windows install then cannot create.
    /// </summary>
    private static readonly SearchValues<char> WindowsForbidden = SearchValues.Create("<>:\"/\\|?*");

    /// <summary>Device names Windows reserves regardless of extension.</summary>
    private static readonly HashSet<string> ReservedNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "CON", "PRN", "AUX", "NUL",
        "COM1", "COM2", "COM3", "COM4", "COM5", "COM6", "COM7", "COM8", "COM9",
        "LPT1", "LPT2", "LPT3", "LPT4", "LPT5", "LPT6", "LPT7", "LPT8", "LPT9",
    };

    /// <summary>A bare file name Windows would accept, checked the same way on every platform.</summary>
    private static bool IsPlainWindowsFileName(string? fileName) =>
        !string.IsNullOrWhiteSpace(fileName)
        && fileName.AsSpan().IndexOfAny(WindowsForbidden) < 0
        && !fileName.Any(c => c < ' ')
        && !fileName.EndsWith(' ')
        && !fileName.EndsWith('.')
        && fileName is not ("." or "..")
        && !ReservedNames.Contains(fileName.Split('.')[0]);

    /// <summary>
    /// Switch an automation on or off without touching its approval.
    /// </summary>
    /// <remarks>
    /// Kept separate from <see cref="Revoke"/> on purpose. Revoking would force the user to read
    /// and approve the whole plan again just to switch something back on, which turns a routine
    /// toggle into a penalty and would teach people to click through the approval prompt.
    /// </remarks>
    public void SetEnabled(string fileName, bool enabled)
    {
        if (disabled is null)
        {
            return;
        }

        var updated = new HashSet<string>(disabled.Read(), StringComparer.OrdinalIgnoreCase);

        if (enabled ? updated.Remove(fileName) : updated.Add(fileName))
        {
            disabled.Write(updated);
        }
    }

    /// <summary>
    /// Record what the user says about whether this automation actually works.
    /// </summary>
    /// <remarks>
    /// Recorded against the current content hash, so the verdict is about a specific version of
    /// the plan and is dropped the moment that version changes. It deliberately does not gate
    /// execution: you have to run an automation to find out whether it works, and marking one as
    /// broken must not become a fourth reason a hotkey silently stops firing.
    /// </remarks>
    public void SetHealth(StoredAutomation automation, AutomationHealth state, string? note = null)
    {
        ArgumentNullException.ThrowIfNull(automation);

        if (health is null)
        {
            return;
        }

        var updated = new Dictionary<string, HealthRecord>(health.Read(), StringComparer.OrdinalIgnoreCase);

        if (state == AutomationHealth.Untested)
        {
            updated.Remove(automation.FileName);
        }
        else
        {
            updated[automation.FileName] =
                new HealthRecord(state, automation.ContentHash, DateTimeOffset.Now, note);
        }

        health.Write(updated);
    }

    /// <summary>Withdraw approval, making the automation inert again.</summary>
    public void Revoke(string fileName)
    {
        var updated = new Dictionary<string, string>(approvals.Read(), StringComparer.OrdinalIgnoreCase);

        if (updated.Remove(fileName))
        {
            approvals.Write(updated);
        }
    }

    /// <summary>
    /// Delete an automation, and everything remembered under its name.
    /// </summary>
    /// <remarks>
    /// Approval, the switch and the verdict are all kept by file name. Left behind, they would
    /// attach themselves to the next automation saved under that name, which could then arrive
    /// switched off for no visible reason.
    /// </remarks>
    /// <param name="directory">The automations folder.</param>
    /// <param name="fileName">Which one.</param>
    /// <param name="deleted">What <see cref="Undelete"/> needs, or null if nothing was deleted.</param>
    /// <returns>Null on success, or why it was not deleted.</returns>
    public string? Delete(string directory, string fileName, out DeletedAutomation? deleted)
    {
        ArgumentNullException.ThrowIfNull(directory);
        deleted = null;

        if (!IsPlainWindowsFileName(fileName)
            || !fileName.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
        {
            return $"\"{fileName}\" is not a valid automation file name.";
        }

        var path = Path.Combine(directory, fileName);
        DeletedAutomation snapshot;

        try
        {
            snapshot = new DeletedAutomation(
                fileName,
                path,
                File.ReadAllBytes(path),
                approvals.Read().GetValueOrDefault(fileName),
                disabled?.Read().Contains(fileName) != true,
                health?.Read().GetValueOrDefault(fileName));

            File.Delete(path);
        }
        catch (Exception ex) when (ex is FileNotFoundException or DirectoryNotFoundException)
        {
            return $"{fileName} is no longer in the automations folder.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not delete {fileName}: {ex.Message}";
        }

        deleted = snapshot;

        try
        {
            Revoke(fileName);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            // The file is gone, so nothing can run. The leftover approval matches only this exact
            // content, which the person had already read and approved.
        }

        SetEnabled(fileName, enabled: true);
        WriteHealth(fileName, null);
        return null;
    }

    /// <summary>
    /// Put back what <see cref="Delete"/> removed.
    /// </summary>
    /// <remarks>
    /// The approval comes back only as the hash it was, for the bytes written here. A file that
    /// was waiting for review before it was deleted is still waiting afterwards.
    /// </remarks>
    /// <returns>Null on success, or why it was not put back.</returns>
    public string? Undelete(DeletedAutomation deleted)
    {
        ArgumentNullException.ThrowIfNull(deleted);

        try
        {
            // CreateNew, so undo can never overwrite something saved under the name since.
            using var stream = new FileStream(deleted.Path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(deleted.Content);
        }
        catch (IOException) when (File.Exists(deleted.Path))
        {
            return $"{deleted.FileName} exists again, so the deleted one was not put back over it.";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return $"Could not put {deleted.FileName} back: {ex.Message}";
        }

        SetEnabled(deleted.FileName, deleted.WasEnabled);
        WriteHealth(deleted.FileName, deleted.Health);

        if (deleted.ApprovedHash is not { } hash)
        {
            return null;
        }

        try
        {
            approvals.Write(new Dictionary<string, string>(approvals.Read(), StringComparer.OrdinalIgnoreCase)
            {
                [deleted.FileName] = hash,
            });
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or CryptographicException)
        {
            return $"{deleted.FileName} is back, but its approval could not be recorded ({ex.Message}). "
                 + "It will not run until you approve it.";
        }

        return null;
    }

    private void WriteHealth(string fileName, HealthRecord? record)
    {
        if (health is null)
        {
            return;
        }

        var updated = new Dictionary<string, HealthRecord>(health.Read(), StringComparer.OrdinalIgnoreCase);

        if (record is not null)
        {
            updated[fileName] = record;
        }
        else if (!updated.Remove(fileName))
        {
            return;
        }

        health.Write(updated);
    }

    /// <summary>SHA-256 of a file's bytes, normalised for line endings.</summary>
    /// <remarks>
    /// Line endings are normalised so that an editor rewriting CRLF as LF — or git doing it on
    /// checkout — does not silently revoke an approval the user already gave. Only a change to
    /// what the plan actually says should count as a change.
    /// </remarks>
    public static string HashOf(string content)
    {
        ArgumentNullException.ThrowIfNull(content);

        var normalised = content.ReplaceLineEndings("\n").Trim();
        return Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(normalised)));
    }

    private StoredAutomation Classify(
        string path,
        IReadOnlyDictionary<string, string> approved,
        IReadOnlySet<string> off,
        IReadOnlyDictionary<string, HealthRecord> verdicts)
    {
        var fileName = Path.GetFileName(path);
        string content;

        try
        {
            content = File.ReadAllText(path);
        }
        catch (IOException ex)
        {
            return new StoredAutomation(
                fileName,
                path,
                null,
                ApprovalStatus.New,
                new ValidationResult([
                    new ValidationError(ValidationLayer.Schema, "", $"Could not read: {ex.Message}"),
                ]),
                "",
                !off.Contains(fileName));
        }

        var hash = HashOf(content);

        var status = !approved.TryGetValue(fileName, out var previous)
            ? ApprovalStatus.New
            : string.Equals(previous, hash, StringComparison.OrdinalIgnoreCase)
                ? ApprovalStatus.Approved
                : ApprovalStatus.Changed;

        var validation = PlanValidator.Validate(content, this.policy);

        Automation? plan = null;
        if (validation.IsValid)
        {
            try
            {
                plan = JsonSerializer.Deserialize<Automation>(content, DslJson.Options);
            }
            catch (JsonException)
            {
                plan = null;
            }
        }

        // A verdict recorded against different content is stale. Discarding it rather than
        // carrying it over is the same rule approval follows, and for the same reason: "I tested
        // this" cannot outlive the thing that was tested.
        var verdict = verdicts.GetValueOrDefault(fileName);
        var current = verdict is not null
            && string.Equals(verdict.ContentHash, hash, StringComparison.OrdinalIgnoreCase)
                ? verdict
                : null;

        return new StoredAutomation(
            fileName,
            path,
            plan,
            status,
            validation,
            hash,
            !off.Contains(fileName),
            current?.State ?? AutomationHealth.Untested,
            current?.Note);
    }
}
