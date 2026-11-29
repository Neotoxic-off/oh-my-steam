namespace OhMySteam.Core.Store;

/// <summary>The outcome of a store operation: a value on success, or an error message saying what failed.</summary>
public sealed record StoreResult<T>(T? Value, string? Error)
    where T : class;
