namespace Snaplume.Core;

/// <summary>
/// A file written on demand, once however many times it is asked for: a call made while it is being written gets the same
/// task. It is written again when the last attempt failed (null) or when the file has been deleted since.
/// </summary>
public sealed class SaveOnce(Func<Task<string?>> save, Func<string, bool>? exists = null)
{
    private readonly Func<string, bool> _exists = exists ?? File.Exists;
    private Task<string?>? _saving;

    /// <summary>The path of the file, written now if needed; null if it could not be written.</summary>
    public Task<string?> GetAsync()
    {
        if (_saving is { IsCompleted: true } done && (!done.IsCompletedSuccessfully || done.Result is not { } path || !_exists(path)))
            _saving = null;
        return _saving ??= save();
    }

    /// <summary>Already written (the capture saved at once): <see cref="GetAsync"/> gives it without writing.</summary>
    public static SaveOnce Saved(string path) => new(() => Task.FromResult<string?>(path)) { _saving = Task.FromResult<string?>(path) };
}
