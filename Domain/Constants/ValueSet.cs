namespace CO4029_BE.Domain.Constants;

/// <summary>A fixed list of text values: matching ignores case, the stored form is the canonical one.</summary>
public sealed class ValueSet
{
    private readonly string[] values;

    public ValueSet(params string[] values) => this.values = values;

    public IReadOnlyList<string> All => values;

    /// <summary>The canonical spelling of <paramref name="value"/>, or null when it is not in the set.</summary>
    public string? Normalize(string? value)
    {
        var trimmed = value?.Trim();
        return string.IsNullOrEmpty(trimmed)
            ? null
            : values.FirstOrDefault(candidate => string.Equals(candidate, trimmed, StringComparison.OrdinalIgnoreCase));
    }

    public bool IsValid(string? value) => Normalize(value) != null;
}
